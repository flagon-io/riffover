/**
 * Hook for a bot challenge on sign-up (a widget on the form plus a server check). None is wired up yet,
 * so every request passes; Better Auth's rate limits are the protection for now. To add one: render the
 * widget in components/account/ChallengeSlot.tsx so its token is sent with the sign-up body (for example
 * as `challengeToken`), and verify that token here with the provider's server API.
 */
export async function verifyChallenge(request: Request | undefined, body: Record<string, unknown>): Promise<boolean> {
  void request;
  void body;
  return true;
}
