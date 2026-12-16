import { useTranslation } from "react-i18next";
import { Button } from "../../../../components/ui/Button/Button";
import { Card } from "../../../../components/ui/Card/Card";
import { Heading } from "../../../../components/ui/Heading/Heading";
import { InlineMessage } from "../../../../components/ui/InlineMessage/InlineMessage";
import { Table, type TableColumn } from "../../../../components/ui/Table/Table";
import type { ChatUserUsageResponse } from "../../../../services/api/generated/api";
import { UsageReportTotals } from "./UsageReportTotals/UsageReportTotals";
import { usageTokenFields } from "./usageTokenFields";
import styles from "./UsageReport.module.less";

interface UsageReportProps {
  title: string;
  rows: ChatUserUsageResponse[] | undefined;
  isError: boolean;
  isLoading: boolean;
  onRefresh: () => void;
  showUsers?: boolean;
  currentUserId?: string;
}

export function UsageReport({
  title,
  rows,
  isError,
  isLoading,
  onRefresh,
  showUsers,
  currentUserId,
}: UsageReportProps) {
  const { t, i18n } = useTranslation();
  const numberFormat = new Intl.NumberFormat(i18n.resolvedLanguage);
  const columns: TableColumn<ChatUserUsageResponse>[] = [
    {
      id: "userId",
      header: t("usage.userId"),
      isRowHeader: true,
      renderCell: (row) => row.userId === currentUserId ? t("chat.you") : row.userId,
    },
    ...usageTokenFields.map((tokenField): TableColumn<ChatUserUsageResponse> => ({
      id: tokenField,
      header: t(`usage.${tokenField}`),
      align: "end",
      renderCell: (row) => numberFormat.format(row[tokenField]),
    })),
  ];

  return (
    <Card className={styles.report}>
      <div className={styles.reportHeading}>
        <Heading level="h2" title={title} />
        <Button variant="secondary" onClick={onRefresh} disabled={isLoading}>
          {t("usage.refresh")}
        </Button>
      </div>
      {isError && (
        <InlineMessage variant="error">{t("usage.error")}</InlineMessage>
      )}
      {isLoading && !rows && <p role="status">{t("usage.loading")}</p>}
      {rows?.length === 0 && <p>{t("usage.empty")}</p>}
      {rows && rows.length > 0 && (
        <>
          <UsageReportTotals rows={rows} numberFormat={numberFormat} />
          {showUsers && (
            <Table
              caption={t("usage.perUser")}
              rows={rows}
              columns={columns}
              getRowKey={(row) => row.userId}
            />
          )}
        </>
      )}
    </Card>
  );
}
