import { useId, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "../../../../components/ui/Button/Button";
import { InlineMessage } from "../../../../components/ui/InlineMessage/InlineMessage";
import { TextArea } from "../../../../components/ui/TextArea/TextArea";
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
      <TextArea
        id={questionId}
        value={draft}
        onChange={(event) => setDraft(event.target.value)}
        rows={3}
        maxLength={MAX_QUESTION_LENGTH}
        required
        readOnly={isSubmitting}
      />
      {sendFailed && <InlineMessage variant="error">{t("chat.sendError")}</InlineMessage>}
      <div className={styles.actions}>
        {isSubmitting && <span role="status">{t("chat.waitingForAnswer")}</span>}
        <Button type="submit" disabled={!canSend}>
          {t("chat.sendQuestion")}
        </Button>
      </div>
    </form>
  );
}
