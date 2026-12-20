import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Card } from "../../../../components/ui/Card/Card";
import {
  useAskChatConversationQuestionMutation,
  useCreateChatConversationMutation,
  useGetChatConversationHistoryInfiniteQuery,
} from "../../services/chatApi";
import { Conversation } from "../Conversation/Conversation";
import { ConversationHistory } from "../ConversationHistory/ConversationHistory";
import styles from "./OrganizationChats.module.less";

export function OrganizationChats({
  organizationId,
}: {
  organizationId: string;
}) {
  const { t } = useTranslation();
  const organizationHeaders = { "X-Organization-Id": organizationId };
  const [selectedId, setSelectedId] = useState<string>();
  const history = useGetChatConversationHistoryInfiniteQuery(
    organizationHeaders,
    {
      refetchOnMountOrArgChange: true,
    },
  );

  const savedConversations =
    history.currentData?.pages.flatMap((page) => page.conversations) ?? [];
  const loadOlderFailed = history.isError && history.direction === "forward";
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
      <ConversationHistory
        conversations={savedConversations}
        selectedId={selectedId}
        isLoading={history.isLoading}
        isCreating={creation.isLoading}
        isBusy={isLoading}
        isFetchingOlder={history.isFetchingNextPage}
        hasOlder={history.hasNextPage}
        listFailed={history.isError && !loadOlderFailed}
        creationFailed={creation.isError}
        loadOlderFailed={loadOlderFailed}
        onCreate={startConversation}
        onSelect={setSelectedId}
        onLoadOlder={() => void history.fetchNextPage()}
        onRetry={() => void history.refetch()}
      />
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
