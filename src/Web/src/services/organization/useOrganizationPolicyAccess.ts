import { api } from "../api/generated/api";
import { useAppSelector } from "../hooks";
import { selectCurrentOrganizationId } from "./organizationSlice";

export const organizationPolicies = {
  knowledgeSearch: "Knowledge.Search",
  documentsRead: "Documents.Read",
  documentsUpload: "Documents.Upload",
  organizationChatUsage: "Chat.OrganizationUsage",
  invite: "Organizations.Invite",
} as const;

export type OrganizationPolicy =
  (typeof organizationPolicies)[keyof typeof organizationPolicies];

export function useOrganizationPolicyAccess() {
  const selectedOrganizationId = useAppSelector(selectCurrentOrganizationId);
  const { data } = api.endpoints.getMe.useQueryState();
  const organizations = data?.organizations ?? [];
  const organization = organizations.find((item) => item.id === selectedOrganizationId);
  const hasSelectableOrganization = organizations.some((item) => item.id && item.name);

  return {
    organizationId: organization?.id,
    isResolving: !data || (!organization && hasSelectableOrganization),
    allows: (policy: OrganizationPolicy) => organization?.allowedPolicies?.includes(policy) === true,
  };
}
