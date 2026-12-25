import type { ReactNode } from "react";
import {
  type OrganizationPolicy,
  useOrganizationPolicyAccess,
} from "../../services/organization/useOrganizationPolicyAccess";

interface RequireOrganizationPolicyProps {
  policy: OrganizationPolicy;
  children: ReactNode;
  pending?: ReactNode;
  fallback?: ReactNode;
}

export function RequireOrganizationPolicy({
  policy,
  children,
  pending = null,
  fallback = null,
}: RequireOrganizationPolicyProps) {
  const { isResolving, allows } = useOrganizationPolicyAccess();

  if (isResolving) return pending;

  return allows(policy) ? children : fallback;
}
