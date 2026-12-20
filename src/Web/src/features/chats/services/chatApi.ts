import {
  api,
  type GetChatConversationsApiArg,
  type GetChatConversationsApiResponse,
} from "../../../services/api/generated/api";

type ConversationHistoryScope = Omit<GetChatConversationsApiArg, "cursor">;

const chatApi = api.enhanceEndpoints({
  addTagTypes: ["ChatConversations", "ChatConversation", "ChatUsage"],
  endpoints: {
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
}).injectEndpoints({
  endpoints: (build) => ({
    getChatConversationHistory: build.infiniteQuery<
      GetChatConversationsApiResponse,
      ConversationHistoryScope,
      string | null
    >({
      infiniteQueryOptions: {
        initialPageParam: null,
        getNextPageParam: (lastPage) => lastPage.nextCursor ?? undefined,
      },
      query: ({ queryArg, pageParam }) => ({
        url: "/api/chat/conversations",
        headers: queryArg,
        params: pageParam === null ? undefined : { cursor: pageParam },
      }),
      providesTags: (_result, _error, args) => [
        { type: "ChatConversations", id: args["X-Organization-Id"] },
      ],
    }),
  }),
});

export const {
  useAskChatConversationQuestionMutation,
  useCreateChatConversationMutation,
  useGetChatConversationQuery,
  useGetChatConversationHistoryInfiniteQuery,
  useGetChatUsageQuery,
  useGetOrganizationChatUsageQuery,
} = chatApi;
