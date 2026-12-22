using Microsoft.AspNetCore.Authorization;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;

namespace EnterpriseKnowledgeHub.Api.Authorization;

public sealed class DocumentAccessRequirement(IReadOnlySet<string> allowedRoles) : IAuthorizationRequirement
{
    private static readonly IReadOnlySet<string> DocumentManagementRoles =
        new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(OrganizationRole.OrganizationOwner),
            nameof(OrganizationRole.OrganizationAdmin),
            nameof(OrganizationRole.KnowledgeManager)
        };

    private static readonly IReadOnlySet<string> OrganizationOwnerRoles =
        new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(OrganizationRole.OrganizationOwner)
        };

    public static readonly DocumentAccessRequirement Read = new(DocumentManagementRoles);

    public static readonly DocumentAccessRequirement KnowledgeSearch = new(
        new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(OrganizationRole.OrganizationOwner),
            nameof(OrganizationRole.OrganizationAdmin),
            nameof(OrganizationRole.KnowledgeManager),
            nameof(OrganizationRole.Employee)
        });

    public static readonly DocumentAccessRequirement Upload = new(OrganizationOwnerRoles);

    public static readonly DocumentAccessRequirement Invite = new(OrganizationOwnerRoles);

    public static readonly DocumentAccessRequirement OrganizationUsage = new(
        new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(OrganizationRole.OrganizationOwner),
            nameof(OrganizationRole.OrganizationAdmin)
        });

    public static readonly DocumentAccessRequirement Diagnostics = new(
        new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(OrganizationRole.OrganizationOwner)
        });

    public bool Allows(string role) => allowedRoles.Count == 0 || allowedRoles.Contains(role);
}
