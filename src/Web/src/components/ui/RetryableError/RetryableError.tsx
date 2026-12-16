import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "../Button/Button";
import { InlineMessage } from "../InlineMessage/InlineMessage";
import styles from "./RetryableError.module.less";

interface RetryableErrorProps {
  children: ReactNode;
  onRetry: () => void;
}

export function RetryableError({ children, onRetry }: RetryableErrorProps) {
  const { t } = useTranslation();

  return (
    <div className={styles.error}>
      <InlineMessage variant="error">{children}</InlineMessage>
      <Button className={styles.retry} variant="secondary" onClick={onRetry}>
        {t("errorModal.retry")}
      </Button>
    </div>
  );
}
