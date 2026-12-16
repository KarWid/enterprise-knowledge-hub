import { useTranslation } from "react-i18next";
import type { ChatTurnResponse } from "../../../../services/api/generated/api";
import styles from "./ChatConversationTurn.module.less";

export function ChatConversationTurn({ turn }: { turn: ChatTurnResponse }) {
  const { t } = useTranslation();

  return (
    <article className={styles.turn}>
      <div className={styles.question}>
        <h3>{t("chat.you")}</h3>
        <p>{turn.question}</p>
      </div>
      <div className={styles.answer}>
        <h3>{t("chat.answer")}</h3>
        <p>{turn.answer}</p>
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
    </article>
  );
}
