namespace EnterpriseKnowledgeHub.Api.Authorization;

public static class Policies
{
    internal static IReadOnlyList<string> OrganizationOverview { get; } = Array.AsReadOnly<string>(
    [
        Knowledge.Search,
        Documents.Read,
        Documents.Upload,
        Chat.OrganizationUsage,
        Organizations.Invite
    ]);

    public static class Documents
    {
        public const string Read = "Documents.Read";
        public const string Upload = "Documents.Upload";
        public const string Diagnostics = "Documents.Diagnostics";
    }

    public static class Organizations
    {
        public const string Invite = "Organizations.Invite";
    }

    public static class Knowledge
    {
        public const string Search = "Knowledge.Search";
    }

    public static class Chat
    {
        public const string OrganizationUsage = "Chat.OrganizationUsage";
    }
}
