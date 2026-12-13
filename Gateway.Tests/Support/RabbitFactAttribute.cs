namespace Gateway.Tests.Support;

/// <summary>
/// Test that needs a real RabbitMQ broker (guest credentials, default port). Set <c>RABBITMQ_TEST_HOST</c> to run it.
/// It is skipped on a workstation without a broker, and never skipped in CI.
/// </summary>
public sealed class RabbitFactAttribute : FactAttribute
{
    public RabbitFactAttribute()
    {
        if (Host is null && Environment.GetEnvironmentVariable("CI") is null)
        {
            Skip = "Set RABBITMQ_TEST_HOST to run the RabbitMQ integration tests.";
        }
    }

    public static string? Host => Environment.GetEnvironmentVariable("RABBITMQ_TEST_HOST");

    public static string Username => Environment.GetEnvironmentVariable("RABBITMQ_TEST_USER") ?? "guest";

    public static string Password => Environment.GetEnvironmentVariable("RABBITMQ_TEST_PASSWORD") ?? "guest";
}
