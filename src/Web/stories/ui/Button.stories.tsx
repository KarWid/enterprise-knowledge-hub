import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";
import { Button } from "../../src/components/ui/Button/Button";

const meta = {
  title: "UI/Button",
  component: Button,
  args: { children: "New chat", onClick: fn() },
} satisfies Meta<typeof Button>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Primary: Story = {};
export const Secondary: Story = { args: { variant: "secondary", children: "Show older chats" } };
export const Disabled: Story = { args: { disabled: true } };
