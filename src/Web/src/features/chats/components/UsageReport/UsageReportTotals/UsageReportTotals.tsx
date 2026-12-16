import { useTranslation } from "react-i18next";
import type { ChatUserUsageResponse } from "../../../../../services/api/generated/api";
import { usageTokenFields } from "../usageTokenFields";
import styles from "./UsageReportTotals.module.less";

interface UsageReportTotalsProps {
  rows: readonly ChatUserUsageResponse[];
  numberFormat: Intl.NumberFormat;
}

export function UsageReportTotals({ rows, numberFormat }: UsageReportTotalsProps) {
  const { t } = useTranslation();

  const metrics = usageTokenFields.map((tokenField) => {
    const totalTokens = rows.reduce((sum, userUsage) => sum + userUsage[tokenField], 0);

    return {
      tokenField,
      label: t(`usage.${tokenField}`),
      formattedTotal: numberFormat.format(totalTokens),
    };
  });

  return (
    <dl className={styles.metrics}>
      {metrics.map((metric) => (
        <div key={metric.tokenField}>
          <dt>{metric.label}</dt>
          <dd>{metric.formattedTotal}</dd>
        </div>
      ))}
    </dl>
  );
}
