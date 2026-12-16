import { useTranslation } from 'react-i18next';
import { login } from '../../../auth/authService';
import { ChatComposer } from '../../chats/components/ChatComposer/ChatComposer';
import { ChatConversationTurn } from '../../chats/components/ChatConversationTurn/ChatConversationTurn';
import styles from './ChatMockup.module.less';

export function ChatMockup() {
  const { t } = useTranslation();

  return (
    <div className={styles.window}>
      <div className={styles.titleBar}>
        <span className={styles.dot} />
        <span className={styles.dot} />
        <span className={styles.dot} />
        <h2 className={styles.titleBarLabel}>{t('landing.chatMockup.aiLabel')}</h2>
      </div>

      <div className={styles.messages}>
        <ChatConversationTurn
          turn={{
            question: t('landing.chatMockup.userMessage'),
            answer: t('landing.chatMockup.aiMessage'),
            citations: [{
              id: 'S1',
              documentTitle: t('landing.chatMockup.sourceTitle'),
              text: t('landing.chatMockup.sourceText'),
            }],
          }}
        />
      </div>

      <div className={styles.inputBar}>
        <ChatComposer actionLabel={t('landing.chatMockup.signInToAsk')} onAction={login}>
          <span className={styles.inputPlaceholder}>{t('landing.chatMockup.signInToAsk')}</span>
        </ChatComposer>
      </div>
    </div>
  );
}
