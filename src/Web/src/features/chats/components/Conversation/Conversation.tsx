import { useGetChatConversationQuery } from "../../services/chatApi";
import { ConversationThread } from "../ConversationThread/ConversationThread";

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
  const {
    currentData: conversation,
    isError,
    isFetching,
    refetch,
  } = useGetChatConversationQuery(
    { conversationId, "X-Organization-Id": organizationId },
    { refetchOnMountOrArgChange: true },
  );

  return (
    <ConversationThread
      conversation={conversation}
      isError={isError}
      isFetching={isFetching}
      isSubmitting={isSubmitting}
      onRetry={() => void refetch()}
      onSubmit={onSubmit}
    />
  );
}
