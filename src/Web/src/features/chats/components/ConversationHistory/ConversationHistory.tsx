import type { CSSProperties } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "../../../../components/ui/Button/Button";
import { Card } from "../../../../components/ui/Card/Card";
import { Heading } from "../../../../components/ui/Heading/Heading";
import { InlineMessage } from "../../../../components/ui/InlineMessage/InlineMessage";
import { RetryableError } from "../../../../components/ui/RetryableError/RetryableError";
import type { ConversationSummaryResponse } from "../../../../services/api/generated/api";
import { ConversationHistoryItem } from "../ConversationHistoryItem/ConversationHistoryItem";
import styles from "./ConversationHistory.module.less";

interface ConversationHistoryProps {
  conversations: readonly ConversationSummaryResponse[];
  selectedId?: string;
  isLoading: boolean;
  isCreating: boolean;
  isBusy: boolean;
  isFetchingOlder: boolean;
  hasOlder: boolean;
  listFailed: boolean;
  creationFailed: boolean;
  loadOlderFailed: boolean;
  width?: CSSProperties["width"];
  onCreate: () => void;
  onSelect: (id: string) => void;
  onLoadOlder: () => void;
  onRetry: () => void;
}

export function ConversationHistory({
  conversations,
  selectedId,
  isLoading,
  isCreating,
  isBusy,
  isFetchingOlder,
  hasOlder,
  listFailed,
  creationFailed,
  loadOlderFailed,
  width,
  onCreate,
  onSelect,
  onLoadOlder,
  onRetry,
}: ConversationHistoryProps) {
  const { t } = useTranslation();

  return (
    <Card className={styles.history} style={{ width }}>
      <div className={styles.heading}>
        <Heading level="h2" title={t("chat.conversations")} />
        <Button className={styles.newChat} onClick={onCreate} disabled={isBusy}>
          <span aria-hidden="true">+</span>
          {isCreating ? t("chat.creating") : t("chat.newConversation")}
        </Button>
      </div>
      <div className={styles.listArea}>
        {creationFailed && (
          <InlineMessage variant="error">{t("chat.createError")}</InlineMessage>
        )}
        {isLoading && <p role="status">{t("chat.loadingConversations")}</p>}
        {listFailed && (
          <RetryableError onRetry={onRetry}>{t("chat.listError")}</RetryableError>
        )}
        {!isLoading && !listFailed && conversations.length === 0 && (
          <p>{t("chat.emptyList")}</p>
        )}
        {conversations.length > 0 && (
          <ul className={styles.conversations} aria-label={t("chat.conversations")}>
            {conversations.map((conversation) => (
              <ConversationHistoryItem
                key={conversation.id}
                conversation={conversation}
                isSelected={conversation.id === selectedId}
                disabled={isBusy}
                onSelect={onSelect}
              />
            ))}
          </ul>
        )}
        {loadOlderFailed && (
          <InlineMessage variant="error">{t("chat.loadOlderError")}</InlineMessage>
        )}
      </div>
      {(hasOlder || loadOlderFailed) && (
        <Button
          className={styles.loadOlder}
          variant="secondary"
          disabled={isFetchingOlder}
          onClick={onLoadOlder}
        >
          {isFetchingOlder ? t("chat.loadingOlder") : t("chat.loadOlder")}
        </Button>
      )}
    </Card>
  );
}
