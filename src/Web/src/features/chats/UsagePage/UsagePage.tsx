import { useTranslation } from "react-i18next";
import { Heading } from "../../../components/ui/Heading/Heading";
import { Section } from "../../../components/ui/Section/Section";
import { useGetMeQuery } from "../../../services/api/generated/api";
import { useAppSelector } from "../../../services/hooks";
import { selectCurrentOrganizationId } from "../../../services/organization/organizationSlice";
import { UsageReport } from "../components/UsageReport/UsageReport";
import {
  useGetChatUsageQuery,
  useGetOrganizationChatUsageQuery,
} from "../services/chatApi";
import styles from "./UsagePage.module.less";

export function UsagePage() {
  const { t } = useTranslation();
  const organizationId = useAppSelector(selectCurrentOrganizationId);
  const { data: user } = useGetMeQuery();
  const organization = user?.organizations?.find(
    (item) => item.id === organizationId,
  );

  const canViewOrganizationUsage =
    organization?.role === "OrganizationOwner" ||
    organization?.role === "OrganizationAdmin";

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
