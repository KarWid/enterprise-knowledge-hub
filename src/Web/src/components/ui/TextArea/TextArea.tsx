import type { ComponentPropsWithRef } from "react";
import styles from "./TextArea.module.less";

export function TextArea({ className, ...props }: ComponentPropsWithRef<"textarea">) {
  const classes = className ? `${styles.textArea} ${className}` : styles.textArea;

  return <textarea className={classes} {...props} />;
}
