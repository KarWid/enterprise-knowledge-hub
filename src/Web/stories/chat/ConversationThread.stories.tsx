import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";
import { ConversationThread } from "../../src/features/chats/components/ConversationThread/ConversationThread";
import type { ChatTurnResponse, ConversationDetailResponse } from "../../src/services/api/generated/api";

const createdAt = "2026-01-15T10:00:00Z";
const leaveTurn: ChatTurnResponse = {
  id: "leave-turn",
  createdAt,
  question: "How do I request time off?",
  answer: [
    "**Submit the request in the HR portal.** [S1]",
    "",
    "1. Open the **Time off** section.",
    "2. Choose the dates and submit the request.",
    "",
    "Your manager reviews it in the same portal. [S1]",
  ].join("\n"),
  hasSufficientContext: true,
  citations: [{
    id: "S1",
    documentId: "example-handbook",
    documentTitle: "Employee handbook",
    chunkId: "example-leave-section",
    sectionPath: "People / Time off",
    text: "Submit time-off requests in the HR portal for your manager to review.",
  }],
};

const conversation: ConversationDetailResponse = {
  id: "leave-conversation",
  title: leaveTurn.question,
  createdAt,
  updatedAt: "2026-01-15T10:02:00Z",
  turns: [leaveTurn],
};

const meta = {
  title: "Chat/ConversationThread",
  component: ConversationThread,
  decorators: [
    (Story) => <div style={{ height: 520, maxWidth: 720 }}><Story /></div>,
  ],
  args: {
    conversation,
    isError: false,
    isFetching: false,
    isSubmitting: false,
    onRetry: fn(),
    onSubmit: fn(async () => {}),
  },
} satisfies Meta<typeof ConversationThread>;

export default meta;
type Story = StoryObj<typeof meta>;

export const WithCitationsAndMarkdown: Story = {};

export const LongThread: Story = {
  args: {
    conversation: {
      ...conversation,
      turns: Array.from({ length: 8 }, (_, index) => ({ ...leaveTurn, id: `turn-${index}` })),
    },
  },
};

export const EmptyThread: Story = {
  args: { conversation: { ...conversation, updatedAt: createdAt, turns: [] } },
};

export const WaitingForAnswer: Story = { args: { isSubmitting: true } };
export const Loading: Story = { args: { conversation: undefined, isFetching: true } };
export const LoadError: Story = { args: { conversation: undefined, isError: true } };
