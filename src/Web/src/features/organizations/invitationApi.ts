import { api } from "../../services/api/generated/api";

const invitationApi = api.enhanceEndpoints({
  endpoints: {
    inviteUserToOrganization: { extraOptions: { maxRetries: 0 } },
    acceptOrganizationInvitation: { extraOptions: { maxRetries: 0 } },
  },
});

export const {
  useInviteUserToOrganizationMutation,
  useAcceptOrganizationInvitationMutation,
} = invitationApi;
