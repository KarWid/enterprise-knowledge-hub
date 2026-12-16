import { useTranslation } from "react-i18next";
import { Card } from "../../../../components/ui/Card/Card";
import { Heading } from "../../../../components/ui/Heading/Heading";
import { RetryableError } from "../../../../components/ui/RetryableError/RetryableError";
import { useGetChatConversationQuery } from "../../services/chatApi";
import { ChatConversationTurn } from "../ChatConversationTurn/ChatConversationTurn";
import { ChatQuestionForm } from "../ChatQuestionForm/ChatQuestionForm";
import styles from "./Conversation.module.less";

interface ConversationProps {
  organizationId: string;
  conversationId: string;
  isSubmitting: boolean;
  onSubmit: (question: string) => Promise<void>;
}

export function Conversation({
  organizationId,
  conversationId,
  isSubmitting,
  onSubmit,
}: ConversationProps) {
  const { t } = useTranslation();

  const {
    currentData: conversation,
    isError,
    isFetching,
    refetch,
  } = useGetChatConversationQuery(
    {
      conversationId,
      "X-Organization-Id": organizationId,
    },
    { refetchOnMountOrArgChange: true },
  );

  return (
    <Card className={styles.thread}>
      {conversation && (
        <Heading
          level="h2"
          title={
            conversation.turns.length
              ? conversation.title
              : t("chat.untitledConversation")
          }
        />
      )}
      {isError && (
        <RetryableError onRetry={() => void refetch()}>
          {t("chat.conversationError")}
        </RetryableError>
      )}
      {!conversation && !isError && isFetching && (
        <p role="status">{t("chat.loadingConversation")}</p>
      )}
      {conversation && (
        <>
          {conversation.turns.length === 0 && <p>{t("chat.firstQuestion")}</p>}
          <div className={styles.turns} aria-live="polite">
            {conversation.turns.map((turn) => (
              <ChatConversationTurn key={turn.id} turn={turn} />
            ))}
          </div>
          <ChatQuestionForm
            isFollowUp={conversation.turns.length > 0}
            canSubmit={!isError && !isFetching}
            isSubmitting={isSubmitting}
            onSubmit={onSubmit}
          />
        </>
      )}
    </Card>
  );
}
