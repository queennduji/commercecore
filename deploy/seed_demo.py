#!/usr/bin/env python3
"""Fills the public demo account with one order in each state, plus a cart.

Run it BEFORE the account becomes read-only, i.e. before DEMO_EMAIL is set on
authentication-service (see deploy/README.md's "Read-only demo" section). Everything goes through
the public API, so the order history it leaves behind is produced by the real checkout, payment and
shipping flows rather than inserted into databases.

Safe to re-run after a failure: an order state that already exists is skipped.

    API_BASE=http://localhost:8080 DEMO_EMAIL=... ADMIN_EMAIL=... python3 deploy/seed_demo.py

Passwords are prompted for, so they stay out of shell history (DEMO_PASSWORD / ADMIN_PASSWORD
override the prompt for unattended runs). Standard library only.
"""

import base64
import getpass
import json
import os
import sys
import time
import urllib.error
import urllib.request

API_BASE = os.environ.get("API_BASE", "http://localhost:8080").rstrip("/")
ROLE_CLAIM = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role"
SHIPPING_ADDRESS = "Demo Shopper\n100 Example Street\nPhoenix, AZ 85004"

# Created in this order, so the most interesting orders are the newest.
SCENARIOS = ["Cancelled", "Refunded", "Delivered", "Shipped", "Paid", "Pending"]

# EasyPost test-mode tracking codes - see ShippingService/README.md.
TRACKING_CODES = {"Shipped": "EZ2000000002", "Delivered": "EZ4000000004"}


class ApiError(Exception):
    def __init__(self, status, method, path, body):
        super().__init__(f"{method} {path} -> {status}: {body}")
        self.status = status


def call(method, path, token=None, body=None):
    headers = {"Accept": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    data = None
    if body is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(body).encode()

    while True:
        request = urllib.request.Request(f"{API_BASE}{path}", data=data, headers=headers, method=method)
        try:
            with urllib.request.urlopen(request, timeout=60) as response:
                raw = response.read()
                return json.loads(raw) if raw else None
        except urllib.error.HTTPError as error:
            # The gateway rate-limits per client; waiting is the whole fix.
            if error.code == 429:
                delay = int(error.headers.get("Retry-After") or 30) + 1
                print(f"  rate limited, waiting {delay}s")
                time.sleep(delay)
                continue
            raise ApiError(error.code, method, path, error.read().decode(errors="replace")) from None


def wait_for(description, probe, timeout=90):
    """Order and shipment state move through Kafka, so poll until the other side has caught up."""
    deadline = time.time() + timeout
    while time.time() < deadline:
        result = probe()
        if result:
            return result
        time.sleep(2)
    sys.exit(f"Timed out waiting for {description}. Check the service logs, then re-run.")


def sign_in(email, password, register_if_missing):
    try:
        return call("POST", "/api/auth/login", body={"email": email, "password": password})["accessToken"]
    except ApiError as error:
        if error.status != 401 or not register_if_missing:
            raise
    print(f"Registering {email}")
    return call("POST", "/api/auth/register", body={"email": email, "password": password})["accessToken"]


def roles_of(token):
    payload = token.split(".")[1]
    claims = json.loads(base64.urlsafe_b64decode(payload + "=" * (-len(payload) % 4)))
    roles = claims.get(ROLE_CLAIM, [])
    return roles if isinstance(roles, list) else [roles]


def products_in_stock():
    products = call("GET", "/api/products?status=Active&pageSize=50")["items"]
    stocked = []
    for product in products:
        records = call("GET", f"/api/inventory/{product['id']}")
        if any(record["available"] >= 5 for record in records):
            stocked.append(product)
        if len(stocked) == len(SCENARIOS) + 2:
            break
    if len(stocked) < 2:
        sys.exit("Need at least 2 active products with 5 or more units available.")
    return stocked


def fill_cart(token, products):
    cart = call("GET", "/api/carts/me", token)
    for item in cart["items"]:
        call("DELETE", f"/api/carts/{cart['id']}/items/{item['productId']}", token)
    for product in products:
        call("POST", f"/api/carts/{cart['id']}/items", token, {"productId": product["id"], "quantity": 1})


def create_order(scenario, demo, admin, products):
    fill_cart(demo, products)
    order_id = call("POST", "/api/orders/checkout", demo, {"shippingAddress": SHIPPING_ADDRESS})["id"]

    if scenario == "Pending":
        return
    if scenario == "Cancelled":
        call("POST", f"/api/orders/{order_id}/cancel", demo)
        return

    call("POST", f"/api/orders/{order_id}/pay", demo, {"paymentMethodId": "pm_card_visa"})
    if scenario == "Paid":
        return
    if scenario == "Refunded":
        call("POST", f"/api/orders/{order_id}/refund", admin)
        return

    def shipment():
        try:
            # Looked up as the customer: this endpoint is ownership-checked.
            return call("GET", f"/api/shipments/order/{order_id}", demo)
        except ApiError as error:
            if error.status == 404:
                return None
            raise

    shipment_id = wait_for("the shipment to be created", shipment)["id"]
    call("POST", f"/api/shipments/{shipment_id}/dispatch", admin,
         {"carrier": "USPS", "trackingCode": TRACKING_CODES[scenario]})

    def order_is(status):
        return lambda: call("GET", f"/api/orders/{order_id}", demo)["status"] == status

    wait_for("the order to become Shipped", order_is("Shipped"))
    if scenario == "Delivered":
        call("POST", f"/api/shipments/{shipment_id}/refresh-tracking", admin)
        wait_for("the order to become Delivered", order_is("Delivered"))


def main():
    demo_email = os.environ.get("DEMO_EMAIL") or sys.exit("Set DEMO_EMAIL.")
    admin_email = os.environ.get("ADMIN_EMAIL") or sys.exit("Set ADMIN_EMAIL.")
    demo_password = os.environ.get("DEMO_PASSWORD") or getpass.getpass(f"Password for {demo_email}: ")
    admin_password = os.environ.get("ADMIN_PASSWORD") or getpass.getpass(f"Password for {admin_email}: ")

    # Admin first: a wrong admin password should fail before anything is created.
    admin = sign_in(admin_email, admin_password, register_if_missing=False)
    if "Admin" not in roles_of(admin):
        sys.exit(f"{admin_email} does not have the Admin role.")

    demo = sign_in(demo_email, demo_password, register_if_missing=True)
    if "Demo" in roles_of(demo):
        sys.exit(f"{demo_email} is already read-only, so it can't be seeded. See deploy/README.md.")
    if "Admin" in roles_of(demo):
        sys.exit("The demo account must not be an admin.")

    existing = {order["status"] for order in call("GET", "/api/orders/me?page=1&pageSize=100", demo)["items"]}
    products = products_in_stock()

    for index, scenario in enumerate(SCENARIOS):
        if scenario in existing:
            print(f"{scenario}: already present, skipping")
            continue
        create_order(scenario, demo, admin, [products[index % len(products)]])
        print(f"{scenario}: created")

    # Last, because checking out empties the cart.
    fill_cart(demo, products[-2:])
    print("Cart: filled")
    print(f"\nDone. Now set DEMO_EMAIL={demo_email} in deploy/.env.prod and recreate authentication-service,")
    print("then open the demo once so the cart is kept permanently.")


if __name__ == "__main__":
    main()
