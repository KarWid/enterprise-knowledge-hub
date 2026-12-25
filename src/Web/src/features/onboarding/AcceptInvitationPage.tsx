import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Link,
  useLocation,
  useNavigate,
  useSearchParams,
} from "react-router-dom";
import { LogoutButton } from "../../components/LogoutButton";
import { Button } from "../../components/ui/Button/Button";
import { InlineMessage } from "../../components/ui/InlineMessage/InlineMessage";
import { useGetMeQuery } from "../../services/api/generated/api";
import { useAppDispatch } from "../../services/hooks";
import { setCurrentOrganizationId } from "../../services/organization/organizationSlice";
import { useAcceptOrganizationInvitationMutation } from "../organizations/invitationApi";
import { forgetInvitationToken, getInvitationToken } from "./invitationLink";
import styles from "./AcceptInvitationPage.module.less";

export function AcceptInvitationPage() {
  const { t } = useTranslation();
  const [search] = useSearchParams();
  const { hash } = useLocation();
  const navigate = useNavigate();
  const dispatch = useAppDispatch();
  const { data, refetch: refetchMe } = useGetMeQuery();
  const [acceptInvitation, { isLoading, isError }] =
    useAcceptOrganizationInvitationMutation();

  const [joinedOrganizationId, setJoinedOrganizationId] = useState<string>();
  const [openingOrganization, setOpeningOrganization] = useState(false);
  const [refreshFailed, setRefreshFailed] = useState(false);

  const invitationId = search.get("invitation");
  const token = getInvitationToken(invitationId, hash);
  const invitation = data?.pendingInvitations?.find(
    (item) => item.id === invitationId,
  );

  async function openOrganization(organizationId: string) {
    setOpeningOrganization(true);
    setRefreshFailed(false);

    const refreshed = await refetchMe();
    setOpeningOrganization(false);

    if (
      !refreshed.data?.organizations?.some((item) => item.id === organizationId)
    ) {
      setRefreshFailed(true);
      return;
    }

    dispatch(setCurrentOrganizationId(organizationId));
    navigate("/chats", { replace: true });
  }

  async function handleContinue() {
    if (joinedOrganizationId) {
      await openOrganization(joinedOrganizationId);
      return;
    }

    if (!invitationId || !invitation || !token || isLoading) return;

    const result = await acceptInvitation({
      invitationId,
      acceptOrganizationInvitationRequest: { token },
    });

    if (!result.data?.id) return;

    forgetInvitationToken(invitationId);
    setJoinedOrganizationId(result.data.id);

    await openOrganization(result.data.id);
  }

  const canContinue = Boolean(joinedOrganizationId || (invitation && token));
  const isBusy = joinedOrganizationId ? openingOrganization : isLoading;
  const actionLabel = joinedOrganizationId
    ? "invitations.openOrganization"
    : "onboarding.acceptInvitationButton";
  const linkMessage =
    invitationId && !invitation
      ? "invitations.invalidLink"
      : "invitations.openLink";
  const errorMessage = refreshFailed
    ? "invitations.refreshFailed"
    : isError && "invitations.invalidLink";

  return (
    <div className={styles.page}>
      <LogoutButton className={styles.logout} />
      <div className={styles.card}>
        <h1 className={styles.heading}>{t("invitations.joinTitle")}</h1>
        {invitation && !joinedOrganizationId && (
          <p className={styles.message}>
            {t("invitations.joinOrganization", {
              organization: invitation.organizationName,
            })}
          </p>
        )}
        {canContinue ? (
          <Button disabled={isBusy} onClick={() => void handleContinue()}>
            {t(isBusy ? "app.pleaseWait" : actionLabel)}
          </Button>
        ) : (
          <InlineMessage>{t(linkMessage)}</InlineMessage>
        )}
        {errorMessage && (
          <InlineMessage variant="error">{t(errorMessage)}</InlineMessage>
        )}
        {(data?.organizations?.length ?? 0) > 0 && (
          <Link to="/chats">{t("nav.chats")}</Link>
        )}
      </div>
    </div>
  );
}
