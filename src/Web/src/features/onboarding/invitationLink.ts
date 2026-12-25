const tokenStoragePrefix = "ekh.invitation.";

export function getInvitationToken(invitationId: string | null, hash: string): string | null {
  if (!invitationId) return null;

  const linkToken = new URLSearchParams(hash.slice(1)).get("invitationToken");
  if (linkToken) return linkToken;

  try {
    return sessionStorage.getItem(tokenStoragePrefix + invitationId);
  } catch {
    return null;
  }
}

export function rememberInvitationToken(invitationId: string, token: string) {
  sessionStorage.setItem(tokenStoragePrefix + invitationId, token);
}

export function forgetInvitationToken(invitationId: string) {
  try {
    sessionStorage.removeItem(tokenStoragePrefix + invitationId);
  } catch {
    // The browser may have disabled session storage.
  }
}
