import { useTranslation } from "react-i18next";
import { Heading } from "../../../components/ui/Heading/Heading";
import { Section } from "../../../components/ui/Section/Section";
import { useGetMeQuery } from "../../../services/api/generated/api";
import {
  organizationPolicies,
  useOrganizationPolicyAccess,
} from "../../../services/organization/useOrganizationPolicyAccess";
import { UsageReport } from "../components/UsageReport/UsageReport";
import {
  useGetChatUsageQuery,
  useGetOrganizationChatUsageQuery,
} from "../services/chatApi";
import styles from "./UsagePage.module.less";

export function UsagePage() {
  const { t } = useTranslation();
  const { organizationId, allows } = useOrganizationPolicyAccess();
  const { data: user } = useGetMeQuery();
  const canViewOrganizationUsage = allows(organizationPolicies.organizationChatUsage);

  const organizationHeaders = { "X-Organization-Id": organizationId ?? "" };
  const personal = useGetChatUsageQuery(organizationHeaders, {
    skip: !organizationId,
    refetchOnMountOrArgChange: true,
  });

  const organizationUsage = useGetOrganizationChatUsageQuery(
    organizationHeaders,
    {
      skip: !organizationId || !canViewOrganizationUsage,
      refetchOnMountOrArgChange: true,
    },
  );

  return (
    <Section className={styles.page}>
      <Heading
        level="h1"
        title={t("usage.title")}
        subtitle={t("usage.subtitle")}
      />
      <UsageReport
        title={t("usage.personal")}
        rows={personal.currentData?.users}
        isError={personal.isError}
        isLoading={personal.isFetching || !organizationId}
        onRefresh={() => void personal.refetch()}
      />
      {canViewOrganizationUsage && (
        <UsageReport
          title={t("usage.organization")}
          rows={organizationUsage.currentData?.users}
          isError={organizationUsage.isError}
          isLoading={organizationUsage.isFetching}
          onRefresh={() => void organizationUsage.refetch()}
          showUsers
          currentUserId={user?.id}
        />
      )}
    </Section>
  );
}
