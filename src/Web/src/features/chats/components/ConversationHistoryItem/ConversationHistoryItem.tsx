import { useTranslation } from "react-i18next";
import type { ConversationSummaryResponse } from "../../../../services/api/generated/api";
import styles from "./ConversationHistoryItem.module.less";

interface ConversationHistoryItemProps {
  conversation: ConversationSummaryResponse;
  isSelected: boolean;
  disabled: boolean;
  onSelect: (id: string) => void;
}

export function ConversationHistoryItem({
  conversation,
  isSelected,
  disabled,
  onSelect,
}: ConversationHistoryItemProps) {
  const { t } = useTranslation();
  const title = conversation.createdAt === conversation.updatedAt
    ? t("chat.untitledConversation")
    : conversation.title;

  return (
    <li>
      <button
        type="button"
        className={styles.conversationLink}
        aria-pressed={isSelected}
        disabled={disabled}
        onClick={() => onSelect(conversation.id)}
      >
        {title}
      </button>
    </li>
  );
}
