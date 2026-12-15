using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Usage.GetChatUsage;

internal sealed record GetChatUsageQuery : IRequest<IReadOnlyList<ChatUserUsage>>;
