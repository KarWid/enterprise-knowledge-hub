import type { Meta, StoryObj } from "@storybook/react-vite";
import { Table } from "../../src/components/ui/Table/Table";

interface UsageExample {
  name: string;
  tokens: number;
}

const meta = {
  title: "UI/Table",
  component: Table<UsageExample>,
  args: {
    caption: "Example usage by user",
    columns: [
      { id: "name", header: "User", isRowHeader: true, renderCell: (row) => row.name },
      { id: "tokens", header: "Tokens", align: "end", renderCell: (row) => row.tokens.toLocaleString("en") },
    ],
    rows: [
      { name: "Alex", tokens: 1240 },
      { name: "Morgan", tokens: 860 },
    ],
    getRowKey: (row) => row.name,
  },
} satisfies Meta<typeof Table<UsageExample>>;

export default meta;
type Story = StoryObj<typeof meta>;

export const WithRowHeaders: Story = {};
