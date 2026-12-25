import { useSearchParams } from 'react-router-dom';
import { LandingPage } from '../features/landing/LandingPage/LandingPage';
import { InvitationSignInPage } from '../features/onboarding/InvitationSignInPage';

export function UnauthenticatedApp() {
  const [search] = useSearchParams();
  return search.has('invitation') ? <InvitationSignInPage /> : <LandingPage />;
}
