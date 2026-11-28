using HabitLoop.Seed;

string? url = Environment.GetEnvironmentVariable("HABITLOOP_URL");
string? password = Environment.GetEnvironmentVariable("DEMO_PASSWORD");
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--url" when i + 1 < args.Length: url = args[++i]; break;
        case "--password" when i + 1 < args.Length: password = args[++i]; break;
        case "-h" or "--help":
            Console.WriteLine("Usage: seed [--url http://localhost:8080] [--password <demo password>]");
            Console.WriteLine("Environment: HABITLOOP_URL, DEMO_PASSWORD (the password must have 8+ characters, a letter and a digit).");
            return 0;
    }
}

if (string.IsNullOrWhiteSpace(password) || password.Length < 8 || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
{
    Console.Error.WriteLine("Set DEMO_PASSWORD (8+ characters with a letter and a digit), e.g. in .env.");
    return 2;
}

using var http = new HttpClient
{
    BaseAddress = new Uri((string.IsNullOrWhiteSpace(url) ? "http://localhost:8080" : url).TrimEnd('/') + "/"),
    Timeout = TimeSpan.FromSeconds(30),
};
try
{
    await new DemoSeeder(http, password, Console.Out).RunAsync();
    return 0;
}
catch (SeedFailedException ex)
{
    Console.Error.WriteLine($"Seed failed: {ex.Message}");
    return 1;
}
