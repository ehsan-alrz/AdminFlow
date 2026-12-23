using System.Text.Json;
using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Auditing;

namespace AdminFlow.UnitTests.Application;

public class AuditLogServiceTests
{
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly Guid EntityId = Guid.NewGuid();
    private readonly FakeAuditRepository _repository = new();
    private readonly AuditLogService _service;

    public AuditLogServiceTests()
    {
        _service = new AuditLogService(_repository);
    }

    [Fact]
    public async Task List_UsesDefaultPagingAndMapsTheRepositoryPage()
    {
        var oldest = Entry(Moment(1), "Oldest");
        var newest = Entry(Moment(2), "Newest");
        _repository.ReturnPage([newest, oldest], totalCount: 2);

        var result = await _service.ListAsync(new AuditLogQuery());

        Assert.True(result.Succeeded);
        Assert.Equal(new AuditLogQuery(1, 25, null, null), _repository.LastQuery);
        var page = Assert.IsType<AuditLogPageDto>(result.Value);
        Assert.Equal(1, page.Page);
        Assert.Equal(25, page.PageSize);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(1, page.TotalPages);
        Assert.Equal(new[] { "Newest", "Oldest" }, page.Items.Select(entry => entry.Summary));
        var first = page.Items[0];
        Assert.Equal(newest.Id, first.Id);
        Assert.Equal(newest.OccurredAtUtc, first.OccurredAtUtc);
        Assert.Equal(ActorId, first.ActorUserId);
        Assert.Equal("admin@example.com", first.ActorEmail);
        Assert.Equal(AuditActions.UserCreated, first.Action);
        Assert.Equal(AuditEntityTypes.User, first.EntityType);
        Assert.Equal(EntityId, first.EntityId);
    }

    [Theory]
    [InlineData(0, 1, 25, 0)]
    [InlineData(1, 1, 25, 1)]
    [InlineData(25, 1, 25, 1)]
    [InlineData(26, 1, 25, 2)]
    [InlineData(50, 1, 25, 2)]
    [InlineData(51, 1, 25, 3)]
    [InlineData(6, 2, 2, 3)]
    public async Task List_ComputesTotalPagesAndEchoesTheRequestedPage(
        int totalCount, int page, int pageSize, int expectedTotalPages)
    {
        _repository.ReturnPage([], totalCount);

        var result = await _service.ListAsync(
            new AuditLogQuery(Page: page, PageSize: pageSize));

        Assert.True(result.Succeeded);
        var pageDto = Assert.IsType<AuditLogPageDto>(result.Value);
        Assert.Equal(page, pageDto.Page);
        Assert.Equal(pageSize, pageDto.PageSize);
        Assert.Equal(totalCount, pageDto.TotalCount);
        Assert.Equal(expectedTotalPages, pageDto.TotalPages);
    }

    [Theory]
    [InlineData(0, 25)]
    [InlineData(-1, 25)]
    [InlineData(1, 0)]
    [InlineData(1, -5)]
    [InlineData(1, 101)]
    public async Task List_WhenPagingIsOutOfRange_ReturnsValidationWithoutQueryingTheRepository(
        int page, int pageSize)
    {
        var result = await _service.ListAsync(
            new AuditLogQuery(Page: page, PageSize: pageSize));

        Assert.False(result.Succeeded);
        Assert.Equal(AuditLogError.Validation, result.Error);
        Assert.NotEmpty(result.Messages);
        Assert.Equal(0, _repository.Calls);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 100)]
    public async Task List_AcceptsPageSizeBoundaries(int page, int pageSize)
    {
        _repository.ReturnPage([], 0);

        var result = await _service.ListAsync(
            new AuditLogQuery(Page: page, PageSize: pageSize));

        Assert.True(result.Succeeded);
        Assert.Equal(pageSize, _repository.LastQuery!.PageSize);
    }

    [Fact]
    public async Task List_TrimsFiltersAndIgnoresBlankOnes()
    {
        _repository.ReturnPage([], 0);

        await _service.ListAsync(new AuditLogQuery(
            Page: 2, PageSize: 10, Action: "  user.created  ", EntityType: "\tUser "));

        Assert.Equal(new AuditLogQuery(2, 10, "user.created", "User"), _repository.LastQuery);

        await _service.ListAsync(new AuditLogQuery(
            Action: "   ", EntityType: ""));

        Assert.Equal(new AuditLogQuery(1, 25, null, null), _repository.LastQuery);
    }

    [Fact]
    public async Task List_WhenTheStoredTimestampHasNoKind_ReturnsItAsUtc()
    {
        var entry = Entry(Moment(1), "Timestamp");
        StampOccurredAt(
            entry, DateTime.SpecifyKind(entry.OccurredAtUtc, DateTimeKind.Unspecified));
        _repository.ReturnPage([entry], totalCount: 1);

        var result = await _service.ListAsync(new AuditLogQuery());

        var occurredAt = Assert.Single(result.Value!.Items).OccurredAtUtc;
        Assert.Equal(DateTimeKind.Utc, occurredAt.Kind);
        Assert.EndsWith("Z\"", JsonSerializer.Serialize(occurredAt));
    }

    [Fact]
    public async Task List_WhenEmpty_ReturnsEmptyPageWithZeroTotalPages()
    {
        _repository.ReturnPage([], totalCount: 0);

        var result = await _service.ListAsync(new AuditLogQuery());

        Assert.True(result.Succeeded);
        Assert.Empty(result.Value!.Items);
        Assert.Equal(0, result.Value.TotalPages);
        Assert.Equal(1, result.Value.Page);
        Assert.Equal(25, result.Value.PageSize);
    }

    private static AuditEntry Entry(DateTime occurredAtUtc, string summary) =>
        AuditEntry.Create(
            ActorId,
            "admin@example.com",
            AuditActions.UserCreated,
            AuditEntityTypes.User,
            EntityId,
            summary,
            occurredAtUtc);

    private static DateTime Moment(int minuteOffset) =>
        new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc).AddMinutes(minuteOffset);

    private static void StampOccurredAt(AuditEntry entry, DateTime value) =>
        typeof(AuditEntry)
            .GetProperty(nameof(AuditEntry.OccurredAtUtc))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(entry, [value]);

    private sealed class FakeAuditRepository : IAuditRepository
    {
        private readonly List<AuditEntry> _items = [];
        private int _totalCount;
        private AuditLogPage? _page;

        public int Calls { get; private set; }

        public AuditLogQuery? LastQuery { get; private set; }

        public void ReturnPage(IReadOnlyList<AuditEntry> items, int totalCount)
        {
            _items.Clear();
            _items.AddRange(items);
            _totalCount = totalCount;
            _page = new AuditLogPage(_items.ToList(), _totalCount);
        }

        public Task<AuditLogPage> ListAsync(
            AuditLogQuery query, CancellationToken ct = default)
        {
            Calls++;
            LastQuery = query;
            return Task.FromResult(_page ?? new AuditLogPage([], 0));
        }

        public Task AddAsync(AuditEntry entry, CancellationToken ct = default)
        {
            _items.Add(entry);
            _totalCount++;
            return Task.CompletedTask;
        }
    }
}
