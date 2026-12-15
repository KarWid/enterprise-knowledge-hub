using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Answering;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Usage;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EnterpriseKnowledgeHub.Modules.Chat;

public static class ChatModule
{
    public static IServiceCollection AddChatModule(
        this IServiceCollection services,
        IConfiguration configuration,
        string connectionStringName)
    {
        services.AddSingleton<IChatInstructionProvider, DefaultChatInstructionProvider>();
        services.AddScoped<GroundedAnswerGenerator>();
        services.AddScoped<ChatUsageRecorder>();
        services.AddDbContext<ChatDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString(connectionStringName)));

        return services;
    }
}
