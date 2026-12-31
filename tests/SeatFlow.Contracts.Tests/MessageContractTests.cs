using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SeatFlow.Messaging;

namespace SeatFlow.Contracts.Tests;

/// <summary>
/// Pins the JSON every service puts on the wire to the files in <c>/contracts</c>. The Python notification
/// service runs its handlers against the same files, so renaming a field here fails a build instead of
/// sending every message to the dead-letter queue in production.
/// </summary>
/// <remarks>
/// For an intended change, run the tests once with <c>UPDATE_CONTRACTS=1</c> and review the diff of the JSON
/// files: a new optional field is safe, a renamed or removed one breaks consumers that are already deployed.
/// </remarks>
public sealed class MessageContractTests
{
    private static readonly Guid BookingId = Guid.Parse("24351c5e-30f9-577f-ac26-754231e3e4cf");
    private static readonly Guid EventId = Guid.Parse("7d0c1f7e-52b5-4c55-9c1e-0f6a3b1d2e4f");
    private static readonly Guid PaymentId = Guid.Parse("b1f8a4d2-6c3e-4f0a-8d57-2e9c7a5b3f10");
    private static readonly DateTimeOffset StartsAt = new(2027, 6, 18, 17, 0, 0, TimeSpan.Zero);

    private const string User = "usr_1";
    private const string Email = "alice@example.com";
    private const string Title = "Jazz Under the Stars";

    private static readonly IReadOnlyList<string> Seats = ["A-1-1", "A-1-2"];

    private static readonly object[] Samples =
    [
        new BookingConfirmed(BookingId, User, Email, EventId, Title, StartsAt, Seats, 2400.50m, "TRY"),
        new BookingCancelled(BookingId, User, Email, Title, Seats, "payment_declined"),
        new BookingExpired(BookingId, User, Email, Title, Seats),
        new BookingRefunded(BookingId, User, Email, Title, 2400.50m, "TRY", "booking_expired"),
        new EventPublished(EventId, Title, "Open Air Theatre", "Istanbul", StartsAt, "TRY",
            [new PublishedSeat("A-1-1", "A", 1, 1, 1200.25m)]),
        new ProcessPayment(BookingId, User, 2400.50m, "TRY", "tok_visa"),
        new RefundPayment(BookingId, PaymentId, "booking_expired"),
        new PaymentSucceeded(BookingId, PaymentId, 2400.50m, "TRY"),
        new PaymentFailed(BookingId, PaymentId, "card_declined"),
        new PaymentRefunded(BookingId, PaymentId, 2400.50m, "TRY"),
    ];

    public static TheoryData<string> MessageNames() =>
        new(ContractTypes().Select(NameOf).Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(MessageNames))]
    public void Wire_format_matches_the_committed_contract(string name)
    {
        var sample = SampleFor(name);
        var actual = JsonSerializer.SerializeToNode(sample, sample.GetType(), MessagingJson.Options)!;
        var path = ContractPath(name);

        if (Environment.GetEnvironmentVariable("UPDATE_CONTRACTS") == "1")
        {
            File.WriteAllText(path, Indented(actual), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        Assert.True(File.Exists(path), $"contracts/{name}.json is missing. Run the tests once with UPDATE_CONTRACTS=1.");
        var expected = JsonNode.Parse(File.ReadAllText(path));

        Assert.True(
            JsonNode.DeepEquals(expected, actual),
            $"The JSON of '{name}' no longer matches contracts/{name}.json.\nExpected:\n{Indented(expected!)}\nActual:\n{Indented(actual)}");
    }

    [Theory]
    [MemberData(nameof(MessageNames))]
    public void Committed_contract_reads_back_without_losing_a_field(string name)
    {
        var type = SampleFor(name).GetType();
        var contract = JsonNode.Parse(File.ReadAllText(ContractPath(name)));

        var message = contract.Deserialize(type, MessagingJson.Options);

        Assert.True(JsonNode.DeepEquals(contract, JsonSerializer.SerializeToNode(message, type, MessagingJson.Options)));
    }

    [Fact]
    public void Every_contract_file_belongs_to_a_message()
    {
        var files = Directory.GetFiles(ContractDirectory(), "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!);

        Assert.Empty(files.Except(ContractTypes().Select(NameOf)));
    }

    private static IEnumerable<Type> ContractTypes() =>
        typeof(MessageAttribute).Assembly.GetExportedTypes().Where(t => t.IsDefined(typeof(MessageAttribute)));

    private static string NameOf(Type type) => type.GetCustomAttribute<MessageAttribute>()!.Name;

    private static object SampleFor(string name) =>
        Samples.SingleOrDefault(s => NameOf(s.GetType()) == name)
        ?? throw new InvalidOperationException($"Add a sample for '{name}' to {nameof(MessageContractTests)}.");

    // Relaxed escaping only keeps the files readable ("+00:00" instead of "\u002B00:00"); values are compared, not text.
    private static readonly JsonSerializerOptions Readable = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string Indented(JsonNode node) => node.ToJsonString(Readable) + "\n";

    private static string ContractPath(string name) => Path.Combine(ContractDirectory(), $"{name}.json");

    private static string ContractDirectory([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "contracts"));
}
