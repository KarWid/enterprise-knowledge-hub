import type { Preview } from "@storybook/react-vite";
import "antd/dist/reset.css";
import "../src/i18n";

const preview: Preview = {
  parameters: {
    layout: "padded",
  },
};

export default preview;
