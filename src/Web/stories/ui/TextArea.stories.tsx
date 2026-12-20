import type { Meta, StoryObj } from "@storybook/react-vite";
import { TextArea } from "../../src/components/ui/TextArea/TextArea";

const meta = {
  title: "UI/TextArea",
  component: TextArea,
  args: { rows: 3, "aria-label": "Question" },
} satisfies Meta<typeof TextArea>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Editable: Story = { args: { placeholder: "Ask a question…" } };
export const ReadOnly: Story = { args: { value: "Where do I file a leave request?", readOnly: true } };
