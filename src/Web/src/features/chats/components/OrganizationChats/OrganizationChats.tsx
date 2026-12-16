import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "../../../../components/ui/Button/Button";
import { Card } from "../../../../components/ui/Card/Card";
import { Heading } from "../../../../components/ui/Heading/Heading";
import { InlineMessage } from "../../../../components/ui/InlineMessage/InlineMessage";
import { RetryableError } from "../../../../components/ui/RetryableError/RetryableError";
import {
  useAskChatConversationQuestionMutation,
  useCreateChatConversationMutation,
  useGetChatConversationsQuery,
} from "../../services/chatApi";
import { Conversation } from "../Conversation/Conversation";
import styles from "./OrganizationChats.module.less";

export function OrganizationChats({
  organizationId,
}: {
  organizationId: string;
}) {
  const { t } = useTranslation();
  const organizationHeaders = { "X-Organization-Id": organizationId };
  const [selectedId, setSelectedId] = useState<string>();
  const conversations = useGetChatConversationsQuery(organizationHeaders, {
    refetchOnMountOrArgChange: true,
  });

  const savedConversations = conversations.currentData ?? [];
  const [createConversation, creation] = useCreateChatConversationMutation();
  const [askQuestion, question] = useAskChatConversationQuestionMutation();
  const isLoading = creation.isLoading || question.isLoading;

  async function startConversation() {
    try {
      const conversation =
        await createConversation(organizationHeaders).unwrap();

      setSelectedId(conversation.id);
    } catch {
      // The mutation exposes the error to the page.
    }
  }

  async function submitQuestion(conversationId: string, text: string) {
    await askQuestion({
      ...organizationHeaders,
      conversationId,
      conversationQuestionRequest: { question: text },
    }).unwrap();
  }

  return (
    <div className={styles.layout}>
      <Card className={styles.history}>
        <Heading level="h2" title={t("chat.conversations")} />
        <Button onClick={startConversation} disabled={isLoading}>
          {creation.isLoading ? t("chat.creating") : t("chat.newConversation")}
        </Button>
        {creation.isError && (
          <InlineMessage variant="error">{t("chat.createError")}</InlineMessage>
        )}
        {conversations.isLoading && (
          <p role="status">{t("chat.loadingConversations")}</p>
        )}
        {conversations.isError && (
          <RetryableError onRetry={() => void conversations.refetch()}>
            {t("chat.listError")}
          </RetryableError>
        )}
        {conversations.isSuccess && savedConversations.length === 0 && (
          <p>{t("chat.emptyList")}</p>
        )}
        {savedConversations.length > 0 && (
          <ul className={styles.conversations}>
            {savedConversations.map((conversation) => (
              <li key={conversation.id}>
                <button
                  type="button"
                  className={styles.conversationLink}
                  aria-pressed={conversation.id === selectedId}
                  disabled={isLoading}
                  onClick={() => setSelectedId(conversation.id)}
                >
                  {conversation.createdAt === conversation.updatedAt
                    ? t("chat.untitledConversation")
                    : conversation.title}
                </button>
              </li>
            ))}
          </ul>
        )}
      </Card>
      {selectedId ? (
        <Conversation
          key={selectedId}
          organizationId={organizationId}
          conversationId={selectedId}
          isSubmitting={question.isLoading}
          onSubmit={(text) => submitQuestion(selectedId, text)}
        />
      ) : (
        <Card className={styles.placeholder}>
          {t("chat.selectConversation")}
        </Card>
      )}
    </div>
  );
}
