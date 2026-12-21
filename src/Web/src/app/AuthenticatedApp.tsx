import { useTranslation } from "react-i18next";
import { NavLink, Navigate, Route, Routes, useSearchParams } from "react-router-dom";
import { UserInfo } from "../components/UserInfo/UserInfo";
import { ChartIcon, ChatIcon, DocumentIcon, EnvelopeIcon } from "../components/icons";
import styles from "./AuthenticatedApp.module.less";
import { useGetMeQuery } from "../services/api/generated/api";
import { UserOnboardingStatusType } from "../services/api/enums";
import { CreateOrganizationPage } from "../features/onboarding/CreateOrganizationPage";
import { AcceptInvitationPage } from "../features/onboarding/AcceptInvitationPage";
import { AccessDeniedPage } from "../features/onboarding/AccessDeniedPage";
import { ChatsPage } from "../features/chats/ChatsPage/ChatsPage";
import { UsagePage } from "../features/chats/UsagePage/UsagePage";
import { DocumentsPage } from "../features/documents/DocumentsPage/DocumentsPage";
import { InviteMemberPage } from "../features/organizations/InviteMemberPage";
import { AuthLoadingPage } from "./AuthLoadingPage";
import { ErrorModal } from "../components/ErrorModal/ErrorModal";
import { CurrentUserLoadErrorModal } from "./CurrentUserLoadErrorModal";
import { LanguageSwitcher } from "../components/LanguageSwitcher/LanguageSwitcher";
import { RequireOrganizationPolicy } from "../components/RequireOrganizationPolicy/RequireOrganizationPolicy";
import { InlineMessage } from "../components/ui/InlineMessage/InlineMessage";
import {
  organizationPolicies,
  useOrganizationPolicyAccess,
} from "../services/organization/useOrganizationPolicyAccess";

const organizationPages = [
  {
    path: "/chats",
    title: "nav.chats",
    Icon: ChatIcon,
    policy: organizationPolicies.knowledgeSearch,
    Page: ChatsPage,
  },
  {
    path: "/documents",
    title: "nav.documents",
    Icon: DocumentIcon,
    policy: organizationPolicies.documentsRead,
    Page: DocumentsPage,
  },
  {
    path: "/usage",
    title: "nav.usage",
    Icon: ChartIcon,
    policy: organizationPolicies.knowledgeSearch,
    Page: UsagePage,
  },
  {
    path: "/invite-member",
    title: "invitations.inviteTitle",
    Icon: EnvelopeIcon,
    policy: organizationPolicies.invite,
    Page: InviteMemberPage,
  },
] as const;

export function AuthenticatedApp() {
  const { t } = useTranslation();
  const [search] = useSearchParams();
  const { data, error, isFetching, refetch } = useGetMeQuery();

  function retryGetMe() {
    void refetch();
  }

  if (data === undefined) {
    if (error !== undefined && !isFetching) {
      return (
        <>
          <AuthLoadingPage message={t("app.pleaseWait")} />
          <CurrentUserLoadErrorModal onRetry={retryGetMe} />
        </>
      );
    }

    return (
      <AuthLoadingPage message={t("app.pleaseWait")} />
    );
  }

  if (search.has("invitation")) {
    return <AcceptInvitationPage />;
  }

  let content: React.ReactNode;
  switch (data.onboardingStatus) {
    case UserOnboardingStatusType.CreateOrganization:
      content = <CreateOrganizationPage />;
      break;
    case UserOnboardingStatusType.AcceptInvitation:
      content = <AcceptInvitationPage />;
      break;
    case UserOnboardingStatusType.AccessDenied:
      content = <AccessDeniedPage />;
      break;
    default:
      content = <AppShell />;
      break;
  }

  const showOnboardingLanguageSwitcher =
    data.onboardingStatus !== UserOnboardingStatusType.Complete;

  return (
    <>
      {content}
      {showOnboardingLanguageSwitcher && (
        <LanguageSwitcher className={styles.onboardingLanguageSwitcher} />
      )}
      <ErrorModal
        error={error}
        fallbackMessage={t("errorModal.genericMessage")}
        onContinue={retryGetMe}
      />
    </>
  );
}

function AppShell() {
  const { t } = useTranslation();
  const { organizationId } = useOrganizationPolicyAccess();

  function navClass({ isActive }: { isActive: boolean }) {
    return `${styles.navItem}${isActive ? ` ${styles.navItemActive}` : ""}`;
  }

  return (
    <div className={styles.shell}>
      <header className={styles.topbar}>
        <span className={styles.topbarLogo}>{t("app.title")}</span>
        <div className={styles.topbarActions}>
          <LanguageSwitcher />
          <UserInfo />
        </div>
      </header>

      <nav className={styles.sidebar}>
        <div className={styles.navSection}>
          <span className={styles.navLabel}>{t("nav.main")}</span>
          {organizationPages.map(({ path, title, Icon, policy }) => (
            <RequireOrganizationPolicy key={path} policy={policy}>
              <NavLink to={path} className={navClass}>
                <Icon className={styles.navIcon} />
                {t(title)}
              </NavLink>
            </RequireOrganizationPolicy>
          ))}
        </div>
      </nav>

      <main className={styles.main}>
        <Routes>
          {organizationPages.map(({ path, policy, Page }) => (
            <Route
              key={path}
              path={path}
              element={(
                <RequireOrganizationPolicy
                  policy={policy}
                  pending={<p role="status">{t("app.pleaseWait")}</p>}
                  fallback={(
                    <InlineMessage variant="error">{t("organization.pageAccessDenied")}</InlineMessage>
                  )}
                >
                  <Page key={organizationId} />
                </RequireOrganizationPolicy>
              )}
            />
          ))}
          <Route path="*" element={<Navigate to="/chats" replace />} />
        </Routes>
      </main>
    </div>
  );
}
