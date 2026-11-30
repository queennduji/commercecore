"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { useQuery } from "@tanstack/react-query";
import { toast } from "sonner";
import { useAuth } from "@/components/auth/AuthProvider";
import { isDemoAvailable } from "@/lib/api/auth";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";

/** One-click entry to the read-only demo account. Renders nothing for signed-in visitors (it
 * would replace their session) or when the backend has no demo configured. */
export function ExploreDemoButton({ className }: { className?: string }) {
  const { email, isLoading, startDemo } = useAuth();
  const router = useRouter();
  const [isStarting, setIsStarting] = useState(false);
  const { data: available } = useQuery({
    queryKey: ["demo-available"],
    queryFn: isDemoAvailable,
    staleTime: 5 * 60_000,
  });

  if (isLoading || email || !available) {
    return null;
  }

  async function handleClick() {
    setIsStarting(true);
    try {
      await startDemo();
      router.push("/orders");
    } catch {
      toast.error("Couldn't start the demo. Please try again.");
    } finally {
      setIsStarting(false);
    }
  }

  return (
    <div className={cn("flex flex-col items-start gap-1.5", className)}>
      <Button variant="outline" size="lg" disabled={isStarting} onClick={handleClick}>
        {isStarting ? "Opening demo…" : "Explore the demo"}
      </Button>
      <p className="text-xs text-muted-foreground">
        No sign-up. A read-only account with real order history and shipment tracking.
      </p>
    </div>
  );
}
