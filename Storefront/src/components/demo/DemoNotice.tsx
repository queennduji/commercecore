/** Explains a disabled control, next to the control. The server is what enforces read-only (see
 * ApiGateway's DemoReadOnlyMiddleware) - this only saves a visitor from a failed click. */
export function DemoNotice({ children }: { children: React.ReactNode }) {
  return <p className="text-xs text-muted-foreground">{children}</p>;
}
