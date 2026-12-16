import type { ChatUserUsageResponse } from "../../../../services/api/generated/api";

export const usageTokenFields = [
  "queryEmbeddingTokens",
  "generationInputTokens",
  "generationOutputTokens",
] as const satisfies readonly (keyof Omit<ChatUserUsageResponse, "userId">)[];
