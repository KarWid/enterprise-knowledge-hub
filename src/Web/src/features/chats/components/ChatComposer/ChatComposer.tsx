import type { ReactNode } from "react";
import { Button } from "../../../../components/ui/Button/Button";
import styles from "./ChatComposer.module.less";

interface ChatComposerProps {
  children: ReactNode;
  actionLabel: string;
  actionType?: "button" | "submit";
  actionDisabled?: boolean;
  onAction?: () => void;
}

export function ChatComposer({
  children,
  actionLabel,
  actionType = "button",
  actionDisabled,
  onAction,
}: ChatComposerProps) {
  return (
    <div className={styles.composer}>
      <div className={styles.input}>{children}</div>
      <Button
        className={styles.sendButton}
        type={actionType}
        aria-label={actionLabel}
        title={actionLabel}
        disabled={actionDisabled}
        onClick={onAction}
      >
        <span aria-hidden="true">↑</span>
      </Button>
    </div>
  );
}
