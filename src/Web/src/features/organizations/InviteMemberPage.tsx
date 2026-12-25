import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "../../components/ui/Button/Button";
import { Card } from "../../components/ui/Card/Card";
import { Heading } from "../../components/ui/Heading/Heading";
import { InlineMessage } from "../../components/ui/InlineMessage/InlineMessage";
import { Section } from "../../components/ui/Section/Section";
import { useOrganizationPolicyAccess } from "../../services/organization/useOrganizationPolicyAccess";
import { useInviteUserToOrganizationMutation } from "./invitationApi";
import styles from "./InviteMemberPage.module.less";

export function InviteMemberPage() {
  const { t } = useTranslation();
  const { organizationId } = useOrganizationPolicyAccess();
  const [invite, { data, isLoading, isError }] =
    useInviteUserToOrganizationMutation();

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!organizationId || isLoading) return;

    const form = new FormData(event.currentTarget);
    const submitter = (event.nativeEvent as SubmitEvent).submitter;

    const resendInvitation = submitter?.getAttribute("value") === "resend";
    void invite({
      organizationId,
      "X-Organization-Id": organizationId,
      inviteUserRequest: {
        email: String(form.get("email") ?? "").trim(),
        resendInvitation,
      },
    });
  }

  const previewUrl =
    data?.previewPath && new URL(data.previewPath, window.location.origin).href;

  return (
    <Section>
      <Heading level="h1" title={t("invitations.inviteTitle")} />
      <Card>
        <form onSubmit={submit} className={styles.form}>
          <label htmlFor="invitation-email">{t("invitations.email")}</label>
          <input
            id="invitation-email"
            name="email"
            type="email"
            maxLength={256}
            required
          />
          <div className={styles.actions}>
            <Button type="submit" disabled={isLoading}>
              {t("invitations.invite")}
            </Button>
            <Button
              type="submit"
              value="resend"
              variant="secondary"
              disabled={isLoading}
            >
              {t("invitations.resend")}
            </Button>
          </div>
        </form>
        {isError && (
          <InlineMessage variant="error">
            {t("invitations.requestFailed")}
          </InlineMessage>
        )}
        {data?.deliveryStatus === "Failed" && (
          <InlineMessage variant="error">
            {t("invitations.deliveryFailed")}
          </InlineMessage>
        )}
        {data?.deliveryStatus === "Sent" && (
          <InlineMessage>{t("invitations.sent")}</InlineMessage>
        )}
        {previewUrl && data?.deliveryStatus === "Simulated" && (
          <InlineMessage>
            <label htmlFor="invitation-preview">
              {t("invitations.simulated")}
            </label>
            <input
              id="invitation-preview"
              value={previewUrl}
              readOnly
              onFocus={(event) => event.target.select()}
            />
          </InlineMessage>
        )}
      </Card>
    </Section>
  );
}
