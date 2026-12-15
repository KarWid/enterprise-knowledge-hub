namespace EnterpriseKnowledgeHub.Api.Authorization;

public static class Policies
{
    public static class Documents
    {
        public const string Read = "Documents.Read";
        public const string Upload = "Documents.Upload";
        public const string Diagnostics = "Documents.Diagnostics";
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
