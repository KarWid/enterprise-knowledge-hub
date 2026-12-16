import { api } from "../../../services/api/generated/api";

const chatApi = api.enhanceEndpoints({
  addTagTypes: ["ChatConversations", "ChatConversation", "ChatUsage"],
  endpoints: {
    getChatConversations: {
      providesTags: (_result, _error, args) => [
        { type: "ChatConversations", id: args["X-Organization-Id"] },
      ],
    },
    createChatConversation: {
      extraOptions: { maxRetries: 0 },
      invalidatesTags: (result, _error, args) => result ? [
        { type: "ChatConversations", id: args["X-Organization-Id"] },
      ] : [],
    },
    getChatConversation: {
      providesTags: (_result, _error, args) => [
        { type: "ChatConversation", id: `${args["X-Organization-Id"]}:${args.conversationId}` },
      ],
    },
    askChatConversationQuestion: {
      extraOptions: { maxRetries: 0 },
      invalidatesTags: (_result, _error, args) => [
        { type: "ChatConversation", id: `${args["X-Organization-Id"]}:${args.conversationId}` },
        { type: "ChatConversations", id: args["X-Organization-Id"] },
        { type: "ChatUsage", id: args["X-Organization-Id"] },
      ],
    },
    getChatUsage: {
      providesTags: (_result, _error, args) => [
        { type: "ChatUsage", id: args["X-Organization-Id"] },
      ],
    },
    getOrganizationChatUsage: {
      providesTags: (_result, _error, args) => [
        { type: "ChatUsage", id: args["X-Organization-Id"] },
      ],
    },
  },
});

export const {
  useAskChatConversationQuestionMutation,
  useCreateChatConversationMutation,
  useGetChatConversationQuery,
  useGetChatConversationsQuery,
  useGetChatUsageQuery,
  useGetOrganizationChatUsageQuery,
} = chatApi;
