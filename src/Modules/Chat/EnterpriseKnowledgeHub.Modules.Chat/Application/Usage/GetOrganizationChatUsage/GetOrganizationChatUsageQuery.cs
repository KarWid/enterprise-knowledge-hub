using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Usage.GetOrganizationChatUsage;

internal sealed record GetOrganizationChatUsageQuery : IRequest<IReadOnlyList<ChatUserUsage>>;
