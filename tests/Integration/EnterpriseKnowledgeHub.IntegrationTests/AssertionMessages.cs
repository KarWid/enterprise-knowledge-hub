using Xunit.Sdk;

namespace EnterpriseKnowledgeHub.IntegrationTests;

internal static class AssertionMessages
{
    public static void AssertWithMessage(string message, Action assertion)
    {
        try
        {
            assertion();
        }
        catch (XunitException exception)
        {
            throw AddContext(message, exception);
        }
    }

    public static async Task<T> AssertWithMessageAsync<T>(string message, Func<Task<T>> assertion)
    {
        try
        {
            return await assertion();
        }
        catch (XunitException exception)
        {
            throw AddContext(message, exception);
        }
    }

    public static async Task AssertWithMessageAsync(string message, Func<Task> assertion)
    {
        try
        {
            await assertion();
        }
        catch (XunitException exception)
        {
            throw AddContext(message, exception);
        }
    }

    public static T AssertWithMessage<T>(string message, Func<T> assertion)
    {
        try
        {
            return assertion();
        }
        catch (XunitException exception)
        {
            throw AddContext(message, exception);
        }
    }

    private static XunitException AddContext(string message, XunitException exception) =>
        new($"{message}{Environment.NewLine}{exception.Message}", exception);
}
