using FreebetTracker.Web.Models;
using FreebetTracker.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FreebetTracker.Web.Pages.Freebets;

public class IndexModel(IFreebetRepository repository, IReminderPauseStore reminderPauseStore) : PageModel
{
    private const int PageSize = 10;

    public IReadOnlyList<Freebet> Freebets { get; private set; } = [];

    public IReadOnlyList<string> AccountOptions { get; private set; } = [];

    public IReadOnlyList<string> PlayerOptions { get; private set; } = [];

    public string StatusFilter { get; private set; } = "All";

    public IReadOnlyList<string> AccountFilter { get; private set; } = [];

    public bool IsAllAccountsSelected =>
        AccountOptions.Count == 0 || AccountFilter.Count == AccountOptions.Count;

    public string PlayerFilter { get; private set; } = "All";

    public string SortBy { get; private set; } = "Priority";

    public bool SortDescending { get; private set; } = true;

    public int PageNumber { get; private set; } = 1;

    public int TotalPages { get; private set; } = 1;

    public int FilteredCount { get; private set; }

    public int TotalCount { get; private set; }

    public DateTimeOffset? PausedUntilUtc { get; private set; }

    public bool IsReminderPauseActive =>
        PausedUntilUtc is not null &&
        PausedUntilUtc > DateTimeOffset.UtcNow;

    private static readonly TimeZoneInfo BusinessTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows()
                ? "Romance Standard Time"
                : "Europe/Copenhagen");

    public DateTime TomorrowInBusinessTimeZone =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, BusinessTimeZone)
            .Date
            .AddDays(1);

    [BindProperty]
    public string? ResumeDate { get; set; }

    [TempData]
    public string? SuccessMessage { get; set; }

    public bool NextSortDescending(string column)
    {
        return string.Equals(SortBy, column, StringComparison.OrdinalIgnoreCase) && !SortDescending;
    }

    public string SortIndicator(string column)
    {
        if (!string.Equals(SortBy, column, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return SortDescending ? " ▼" : " ▲";
    }

    public async Task OnGetAsync(
        string? sortBy,
        bool sortDescending,
        string? statusFilter,
        List<string>? accountFilter,
        bool accountFilterSubmitted = false,
        string? playerFilter = null,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        PausedUntilUtc = await reminderPauseStore.GetPausedUntilAsync(cancellationToken);

        StatusFilter = statusFilter?.ToLowerInvariant() switch
        {
            "all" => "All",
            "used" => "Used",
            "unused" => "Unused",
            _ => "Unused"
        };

        var normalizedSortBy = sortBy?.ToLowerInvariant() switch
        {
            "account" => "Account",
            "player" => "Player",
            "amount" => "Amount",
            "expirydate" => "ExpiryDate",
            "terms" => "Terms",
            "priority" => "Priority",
            "isused" => "IsUsed",
            _ => null
        };

        if (normalizedSortBy is null)
        {
            SortBy = "Priority";
            SortDescending = true;
        }
        else
        {
            SortBy = normalizedSortBy;
            SortDescending = sortDescending;
        }

        var freebets = (await repository.GetAllAsync(cancellationToken)).ToList();

        TotalCount = freebets.Count;

        // 1. Filtrér efter status først.
        IEnumerable<Freebet> statusFilteredFreebets = StatusFilter switch
        {
            "Unused" => freebets.Where(f => !f.IsUsed),
            "Used" => freebets.Where(f => f.IsUsed),
            _ => freebets
        };

        var statusFilteredList = statusFilteredFreebets.ToList();

        // 2. Byg Konto- og Spiller-filtre ud fra statusfiltrerede freebets.
        //    Filtrene påvirker ikke hinandens valgmuligheder.
        AccountOptions = statusFilteredList
            .Select(f => f.Account)
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
            .ToList();

        PlayerOptions = statusFilteredList
            .Select(f => f.Player)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // 3. Normalisér de valgte filtre mod de aktuelle muligheder.
        //    Som default er alle konti valgt.
        if (!accountFilterSubmitted && (accountFilter is null || accountFilter.Count == 0))
        {
            AccountFilter = AccountOptions.ToList();
        }
        else
        {
            var normalized = NormalizeMultiFilter(accountFilter, AccountOptions);

            // Hvis brugeren havde valgt specifikke konti, men ingen af dem findes efter statusskift,
            // falder filteret tilbage til alle konti.
            AccountFilter = normalized.Count == 0 && accountFilter is { Count: > 0 }
                ? AccountOptions.ToList()
                : normalized;
        }

        PlayerFilter = NormalizeFilter(playerFilter, PlayerOptions);

        // 4. Anvend Konto- og Spiller-filtrene.
        IEnumerable<Freebet> filteredFreebets = statusFilteredList;

        if (!IsAllAccountsSelected)
        {
            filteredFreebets = filteredFreebets.Where(f =>
                AccountFilter.Contains(f.Account, StringComparer.OrdinalIgnoreCase));
        }

        if (PlayerFilter != "All")
        {
            filteredFreebets = filteredFreebets.Where(f =>
                string.Equals(f.Player, PlayerFilter, StringComparison.OrdinalIgnoreCase));
        }

        // 5. Sortér.
        var sorted = SortBy switch
        {
            "Account" => SortDescending
                ? filteredFreebets.OrderByDescending(f => f.Account)
                : filteredFreebets.OrderBy(f => f.Account),

            "Player" => SortDescending
                ? filteredFreebets.OrderByDescending(f => f.Player)
                : filteredFreebets.OrderBy(f => f.Player),

            "Amount" => SortDescending
                ? filteredFreebets.OrderByDescending(f => f.Amount)
                : filteredFreebets.OrderBy(f => f.Amount),

            "ExpiryDate" => SortDescending
                ? filteredFreebets.OrderByDescending(f => f.ExpiryDate)
                : filteredFreebets.OrderBy(f => f.ExpiryDate),

            "Terms" => SortDescending
                ? filteredFreebets.OrderByDescending(f => f.Terms)
                : filteredFreebets.OrderBy(f => f.Terms),

            "Priority" => SortDescending
                ? filteredFreebets.OrderByDescending(f => f.Priority).ThenBy(f => f.ExpiryDate)
                : filteredFreebets.OrderBy(f => f.Priority).ThenBy(f => f.ExpiryDate),

            "IsUsed" => SortDescending
                ? filteredFreebets.OrderByDescending(f => f.IsUsed)
                : filteredFreebets.OrderBy(f => f.IsUsed),

            _ => filteredFreebets
                .OrderByDescending(f => f.Priority)
                .ThenBy(f => f.ExpiryDate)
        };

        var sortedList = sorted.ToList();

        // 6. Paginering.
        FilteredCount = sortedList.Count;
        TotalPages = Math.Max(1, (int)Math.Ceiling(FilteredCount / (double)PageSize));
        PageNumber = Math.Clamp(pageNumber, 1, TotalPages);

        Freebets =
        [
            .. sortedList
            .Skip((PageNumber - 1) * PageSize)
            .Take(PageSize)
        ];
    }

    private static IReadOnlyList<string> NormalizeMultiFilter(
        IEnumerable<string>? filters,
        IReadOnlyList<string> options)
    {
        if (filters is null)
        {
            return [];
        }

        var normalized = new List<string>();

        foreach (var raw in filters)
        {
            if (string.IsNullOrWhiteSpace(raw) || string.Equals(raw, "All", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var directMatch = options.FirstOrDefault(option =>
                string.Equals(option, raw, StringComparison.OrdinalIgnoreCase));

            if (directMatch is not null)
            {
                if (!normalized.Contains(directMatch, StringComparer.OrdinalIgnoreCase))
                {
                    normalized.Add(directMatch);
                }

                continue;
            }

            foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var match = options.FirstOrDefault(option =>
                    string.Equals(option, part, StringComparison.OrdinalIgnoreCase));

                if (match is not null && !normalized.Contains(match, StringComparer.OrdinalIgnoreCase))
                {
                    normalized.Add(match);
                }
            }
        }

        return normalized;
    }

    private static string NormalizeFilter(string? filter, IReadOnlyList<string> options)
    {
        if (string.IsNullOrWhiteSpace(filter) || string.Equals(filter, "All", StringComparison.OrdinalIgnoreCase))
        {
            return "All";
        }

        return options.FirstOrDefault(option => string.Equals(option, filter, StringComparison.OrdinalIgnoreCase)) ?? "All";
    }

    public async Task<IActionResult> OnPostDeleteAsync(
        string id,
        string? sortBy,
        bool sortDescending,
        string? statusFilter,
        List<string>? accountFilter,
        bool accountFilterSubmitted = false,
        string? playerFilter = null,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        var existing = await repository.GetByIdAsync(id, cancellationToken);

        if (existing is null)
        {
            return NotFound();
        }

        await repository.DeleteAsync(existing, cancellationToken);

        TempData["SuccessMessage"] = "Freebet er slettet";

        return RedirectToPage("./Index", new
        {
            sortBy,
            sortDescending,
            statusFilter,
            accountFilter,
            accountFilterSubmitted = accountFilterSubmitted ? (bool?)true : null,
            playerFilter,
            pageNumber
        });
    }

    public async Task<IActionResult> OnPostMarkAsUsedAsync(
        string id,
        string? sortBy,
        bool sortDescending,
        string? statusFilter,
        List<string>? accountFilter,
        bool accountFilterSubmitted = false,
        string? playerFilter = null,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        var freebet = await repository.GetByIdAsync(id, cancellationToken);

        if (freebet is null)
        {
            return NotFound();
        }

        freebet.IsUsed = true;
        await repository.UpdateAsync(freebet, cancellationToken);
        await Task.Delay(1500, cancellationToken);

        SuccessMessage = "Freebettet er markeret som brugt.";

        return RedirectToPage("./Index", new
        {
            sortBy,
            sortDescending,
            statusFilter,
            accountFilter,
            accountFilterSubmitted = accountFilterSubmitted ? (bool?)true : null,
            playerFilter,
            pageNumber
        });
    }

    public async Task<IActionResult> OnPostSetReminderPauseAsync(CancellationToken cancellationToken = default)
    {
        if (!DateOnly.TryParseExact(ResumeDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var resumeDate))
        {
            TempData["ErrorMessage"] = "Vælg en gyldig genoptagelsesdato.";
            return RedirectToPage("./Index");
        }

        var resumeTimestampUtc = new DateTimeOffset(resumeDate.Year, resumeDate.Month, resumeDate.Day, 0, 0, 0, TimeSpan.Zero);

        if (resumeTimestampUtc <= DateTimeOffset.UtcNow)
        {
            TempData["ErrorMessage"] = "Genoptagelsesdatoen skal være i fremtiden.";
            return RedirectToPage("./Index");
        }

        await reminderPauseStore.SetPausedUntilAsync(resumeTimestampUtc, cancellationToken);

        TempData["SuccessMessage"] = $"Påmindelserne genoptages den {resumeDate:dd-MM-yyyy}.";

        return RedirectToPage("./Index");
    }

    public async Task<IActionResult> OnPostClearReminderPauseAsync(CancellationToken cancellationToken = default)
    {
        await reminderPauseStore.ClearPauseAsync(cancellationToken);

        TempData["SuccessMessage"] = "Pausen for påmindelser er fjernet.";

        return RedirectToPage("./Index");
    }

    public IReadOnlyList<int?> GetVisiblePages()
    {
        if (TotalPages <= 7)
        {
            return Enumerable.Range(1, TotalPages)
                .Select(p => (int?)p)
                .ToList();
        }

        if (PageNumber <= 4)
        {
            return [1, 2, 3, 4, 5, null, TotalPages];
        }

        if (PageNumber >= TotalPages - 3)
        {
            return [1, null, TotalPages - 4, TotalPages - 3, TotalPages - 2, TotalPages - 1, TotalPages];
        }

        return [1, null, PageNumber - 1, PageNumber, PageNumber + 1, null, TotalPages];
    }

    public Dictionary<string, string> GetSortRoute(string column)
    {
        var route = new Dictionary<string, string>
        {
            ["sortBy"] = column,
            ["sortDescending"] = NextSortDescending(column).ToString().ToLowerInvariant(),
            ["statusFilter"] = StatusFilter,
            ["playerFilter"] = PlayerFilter
        };

        AddAccountFilterToRoute(route);

        return route;
    }

    public Dictionary<string, string> GetPageRoute(int pageNumber)
    {
        var route = new Dictionary<string, string>
        {
            ["pageNumber"] = pageNumber.ToString(),
            ["sortDescending"] = SortDescending.ToString().ToLowerInvariant(),
            ["statusFilter"] = StatusFilter,
            ["playerFilter"] = PlayerFilter
        };

        AddAccountFilterToRoute(route);

        if (!string.IsNullOrEmpty(SortBy))
        {
            route["sortBy"] = SortBy;
        }

        return route;
    }

    private void AddAccountFilterToRoute(Dictionary<string, string> route)
    {
        if (IsAllAccountsSelected)
        {
            return;
        }

        route["accountFilterSubmitted"] = "true";

        if (AccountFilter.Count > 0)
        {
            route["accountFilter"] = string.Join(",", AccountFilter);
        }
    }
}