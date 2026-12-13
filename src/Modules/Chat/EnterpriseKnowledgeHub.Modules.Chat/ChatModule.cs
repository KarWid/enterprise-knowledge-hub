using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;
using EnterpriseKnowledgeHub.Modules.Chat.Application;
using Microsoft.Extensions.DependencyInjection;

namespace EnterpriseKnowledgeHub.Modules.Chat;

public static class ChatModule
{
    public static IServiceCollection AddChatModule(this IServiceCollection services) =>
        services.AddSingleton<IChatInstructionProvider, DefaultChatInstructionProvider>();
}
