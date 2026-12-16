import { useId, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { InlineMessage } from "../../../../components/ui/InlineMessage/InlineMessage";
import { TextArea } from "../../../../components/ui/TextArea/TextArea";
import { ChatComposer } from "../ChatComposer/ChatComposer";
import styles from "./ChatQuestionForm.module.less";

const MAX_QUESTION_LENGTH = 4000;

interface ChatQuestionFormProps {
  isFollowUp: boolean;
  canSubmit: boolean;
  isSubmitting: boolean;
  onSubmit: (question: string) => Promise<void>;
}

export function ChatQuestionForm({
  isFollowUp,
  canSubmit,
  isSubmitting,
  onSubmit,
}: ChatQuestionFormProps) {
  const { t } = useTranslation();
  const questionId = useId();
  const [draft, setDraft] = useState("");
  const [sendFailed, setSendFailed] = useState(false);
  const question = draft.trim();
  const canSend = canSubmit && !isSubmitting && question.length > 0;

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!canSend) return;

    setSendFailed(false);
    try {
      await onSubmit(question);
      setDraft("");
    } catch {
      setSendFailed(true);
    }
  }

  return (
    <form className={styles.form} onSubmit={submit}>
      <label htmlFor={questionId}>{t(isFollowUp ? "chat.followUp" : "chat.question")}</label>
      <ChatComposer actionLabel={t("chat.sendQuestion")} actionType="submit" actionDisabled={!canSend}>
        <TextArea
          className={styles.question}
          id={questionId}
          value={draft}
          placeholder={t("chat.questionPlaceholder")}
          onChange={(event) => setDraft(event.target.value)}
          rows={3}
          maxLength={MAX_QUESTION_LENGTH}
          required
          readOnly={isSubmitting}
        />
      </ChatComposer>
      {sendFailed && <InlineMessage variant="error">{t("chat.sendError")}</InlineMessage>}
      {isSubmitting && <span role="status">{t("chat.waitingForAnswer")}</span>}
    </form>
  );
}
