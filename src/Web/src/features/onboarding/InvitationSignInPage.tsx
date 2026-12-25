import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useSearchParams } from "react-router-dom";
import { login } from "../../auth/authService";
import { Button } from "../../components/ui/Button/Button";
import { InlineMessage } from "../../components/ui/InlineMessage/InlineMessage";
import { getInvitationToken, rememberInvitationToken } from "./invitationLink";
import styles from "./AcceptInvitationPage.module.less";

export function InvitationSignInPage() {
  const { t } = useTranslation();
  const [search] = useSearchParams();
  const { hash } = useLocation();
  const [failed, setFailed] = useState(false);

  async function signIn() {
    try {
      setFailed(false);
      const invitationId = search.get("invitation");
      const token = getInvitationToken(invitationId, hash);

      if (invitationId && token) {
        rememberInvitationToken(invitationId, token);
        const url = new URL(window.location.href);
        url.hash = "";
        window.history.replaceState(window.history.state, "", url);
      }
      await login();
    } catch {
      setFailed(true);
    }
  }

  return (
    <div className={styles.page}>
      <div className={styles.card}>
        <h1 className={styles.heading}>{t("invitations.joinTitle")}</h1>
        <p className={styles.message}>{t("invitations.signIn")}</p>
        <Button onClick={() => void signIn()}>{t("auth.logIn")}</Button>
        {failed && (
          <InlineMessage variant="error">
            {t("errorModal.genericMessage")}
          </InlineMessage>
        )}
      </div>
    </div>
  );
}
