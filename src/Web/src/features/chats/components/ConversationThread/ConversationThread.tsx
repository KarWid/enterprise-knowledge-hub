import { useLayoutEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { Card } from "../../../../components/ui/Card/Card";
import { Heading } from "../../../../components/ui/Heading/Heading";
import { RetryableError } from "../../../../components/ui/RetryableError/RetryableError";
import type { ConversationDetailResponse } from "../../../../services/api/generated/api";
import { ChatConversationTurn } from "../ChatConversationTurn/ChatConversationTurn";
import { ChatQuestionForm } from "../ChatQuestionForm/ChatQuestionForm";
import styles from "./ConversationThread.module.less";

interface ConversationThreadProps {
  conversation?: ConversationDetailResponse;
  isError: boolean;
  isFetching: boolean;
  isSubmitting: boolean;
  onRetry: () => void;
  onSubmit: (question: string) => Promise<void>;
}

export function ConversationThread({
  conversation,
  isError,
  isFetching,
  isSubmitting,
  onRetry,
  onSubmit,
}: ConversationThreadProps) {
  const { t } = useTranslation();
  const messages = useRef<HTMLDivElement>(null);
  const followLatest = useRef(true);
  const turns = conversation?.turns;
  const lastTurnId = turns?.[turns.length - 1]?.id;

  function scrollToLatest() {
    const region = messages.current;
    if (region) {
      region.scrollTop = region.scrollHeight;
    }
  }

  useLayoutEffect(() => {
    if (followLatest.current) scrollToLatest();
  }, [lastTurnId]);

  function updateScrollPosition() {
    const region = messages.current;
    if (region) {
      const distanceFromBottom = region.scrollHeight - region.scrollTop - region.clientHeight;
      followLatest.current = distanceFromBottom <= 48;
    }
  }

  function submitQuestion(question: string) {
    followLatest.current = true;
    scrollToLatest();
    return onSubmit(question);
  }

  return (
    <Card className={styles.thread}>
      {conversation && (
        <Heading
          level="h2"
          title={conversation.turns.length ? conversation.title : t("chat.untitledConversation")}
        />
      )}
      <div
        ref={messages}
        className={styles.messages}
        onScroll={updateScrollPosition}
        role="region"
        aria-label={t("chat.messages")}
        tabIndex={0}
      >
        {isError && (
          <RetryableError onRetry={onRetry}>{t("chat.conversationError")}</RetryableError>
        )}
        {!conversation && !isError && isFetching && (
          <p role="status">{t("chat.loadingConversation")}</p>
        )}
        {turns?.length === 0 && <p>{t("chat.firstQuestion")}</p>}
        <div className={styles.turns} aria-live="polite">
          {turns?.map((turn) => <ChatConversationTurn key={turn.id} turn={turn} />)}
        </div>
      </div>
      {conversation && (
        <ChatQuestionForm
          isFollowUp={conversation.turns.length > 0}
          canSubmit={!isError && !isFetching}
          isSubmitting={isSubmitting}
          onSubmit={submitQuestion}
        />
      )}
    </Card>
  );
}
