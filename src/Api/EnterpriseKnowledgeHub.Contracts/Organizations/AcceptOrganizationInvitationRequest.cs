using System.ComponentModel.DataAnnotations;

namespace EnterpriseKnowledgeHub.Contracts.Organizations;

public sealed record AcceptOrganizationInvitationRequest(
    [Required, RegularExpression("^[0-9A-Fa-f]{64}$")] string Token);
