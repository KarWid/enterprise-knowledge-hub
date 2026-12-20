import Markdown from "react-markdown";
import { useTranslation } from "react-i18next";
import type { ChatCitationResponse, ChatTurnResponse } from "../../../../services/api/generated/api";
import styles from "./ChatConversationTurn.module.less";

type ChatTurnContent = Pick<ChatTurnResponse, "question" | "answer"> & {
  citations: readonly Pick<ChatCitationResponse, "id" | "documentTitle" | "sectionPath" | "text">[];
};

export function ChatConversationTurn({ turn }: { turn: ChatTurnContent }) {
  const { t } = useTranslation();

  return (
    <article className={styles.turn}>
      <div className={styles.question}>
        <h3 className={styles.speaker}>{t("chat.you")}</h3>
        <p>{turn.question}</p>
      </div>
      <div className={styles.answerRow}>
        <span className={styles.avatar} aria-hidden="true">✦</span>
        <div className={styles.answer}>
          <h3 className={styles.speaker}>{t("chat.answer")}</h3>
          <div className={styles.markdown}>
            <Markdown skipHtml disallowedElements={["img"]}>{turn.answer}</Markdown>
          </div>
          {turn.citations.length > 0 && (
            <ul className={styles.citations} aria-label={t("chat.citations")}>
              {turn.citations.map((citation) => (
                <li key={citation.id}>
                  <details>
                    <summary>[{citation.id}] {citation.documentTitle}</summary>
                    {citation.sectionPath && <p className={styles.sectionPath}>{citation.sectionPath}</p>}
                    <blockquote>{citation.text}</blockquote>
                  </details>
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </article>
  );
}
