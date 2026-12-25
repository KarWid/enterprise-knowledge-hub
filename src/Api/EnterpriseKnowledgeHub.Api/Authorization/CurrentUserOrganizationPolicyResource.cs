using EnterpriseKnowledgeHub.Application.Queries.GetCurrentUserOverview;

namespace EnterpriseKnowledgeHub.Api.Authorization;

// The overview query loads active memberships for the authenticated user.
internal sealed record CurrentUserOrganizationPolicyResource(OrganizationOverviewItem Membership);
