import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";
import { ConversationHistory } from "../../src/features/chats/components/ConversationHistory/ConversationHistory";

const examples = [
  "How do I request time off?",
  "Where can I find the employee handbook?",
  "What equipment is available?",
  "When should the plan be reviewed?",
];

const meta = {
  title: "Chat/ConversationHistory",
  component: ConversationHistory,
  decorators: [
    (Story) => <div style={{ display: "grid", height: 400, maxWidth: 435 }}><Story /></div>,
  ],
  args: {
    conversations: Array.from({ length: 20 }, (_, index) => ({
      id: String(index),
      title: examples[index % examples.length],
      createdAt: "2026-01-15T10:00:00Z",
      updatedAt: "2026-01-15T10:02:00Z",
    })),
    selectedId: "0",
    isLoading: false,
    isCreating: false,
    isBusy: false,
    isFetchingOlder: false,
    hasOlder: true,
    listFailed: false,
    creationFailed: false,
    loadOlderFailed: false,
    onCreate: fn(),
    onSelect: fn(),
    onLoadOlder: fn(),
    onRetry: fn(),
  },
} satisfies Meta<typeof ConversationHistory>;

export default meta;
type Story = StoryObj<typeof meta>;

export const WithOlderChats: Story = {};
export const CustomWidth: Story = { args: { width: 320 } };
export const EmptyHistory: Story = { args: { conversations: [], hasOlder: false } };
export const LoadingOlderChats: Story = { args: { isFetchingOlder: true } };
export const LoadOlderError: Story = { args: { loadOlderFailed: true } };
