import { useTranslation } from "react-i18next";
import { Heading } from "../../../components/ui/Heading/Heading";
import { Section } from "../../../components/ui/Section/Section";
import { useAppSelector } from "../../../services/hooks";
import { selectCurrentOrganizationId } from "../../../services/organization/organizationSlice";
import { OrganizationChats } from "../components/OrganizationChats/OrganizationChats";
import styles from "./ChatsPage.module.less";

export function ChatsPage() {
  const { t } = useTranslation();
  const organizationId = useAppSelector(selectCurrentOrganizationId);

  return (
    <Section className={styles.page}>
      <Heading level="h1" title={t("nav.chats")} />
      {organizationId ? (
        <OrganizationChats key={organizationId} organizationId={organizationId} />
      ) : (
        <p role="status">{t("app.pleaseWait")}</p>
      )}
    </Section>
  );
}
