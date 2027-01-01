using System.Globalization;
using System.Resources;

namespace KotoList.Mcp;

/// <summary>利用者の目に触れるエラーの文（Resources\Messages.resx と MessagesJa.resx）。言語は <see cref="CultureInfo.CurrentUICulture"/>。</summary>
internal static class Messages
{
    private static readonly ResourceManager English = new("KotoList.Mcp.Resources.Messages", typeof(Messages).Assembly);

    private static readonly ResourceManager Japanese = new("KotoList.Mcp.Resources.MessagesJa", typeof(Messages).Assembly);

    public static string DatabaseNotReady => Get(nameof(DatabaseNotReady));

    public static string ListNotFound => Get(nameof(ListNotFound));

    public static string TaskNotFound => Get(nameof(TaskNotFound));

    public static string SpecifyOneList => Get(nameof(SpecifyOneList));

    public static string EmptyQuery => Get(nameof(EmptyQuery));

    public static string InvalidArguments => Get(nameof(InvalidArguments));

    public static string StepNotFound => Get(nameof(StepNotFound));

    public static string EmptyText => Get(nameof(EmptyText));

    public static string NothingToChange => Get(nameof(NothingToChange));

    public static string SetAndClear => Get(nameof(SetAndClear));

    public static string InvalidReminder => Get(nameof(InvalidReminder));

    public static string ReminderInPast => Get(nameof(ReminderInPast));

    public static string Busy => Get(nameof(Busy));

    public static string NotLicensed => Get(nameof(NotLicensed));

    public static string LicenseUnknown => Get(nameof(LicenseUnknown));

    public static string InvalidRecurrence(int maximumInterval) =>
        string.Format(CultureInfo.CurrentCulture, Get(nameof(InvalidRecurrence)), maximumInterval);

    public static string SameNameLists(string name, int count) =>
        string.Format(CultureInfo.CurrentCulture, Get(nameof(SameNameLists)), name, count);

    public static string InvalidLimit(int maximum) =>
        string.Format(CultureInfo.CurrentCulture, Get(nameof(InvalidLimit)), maximum);

    public static string TextTooLong(int maximum) =>
        string.Format(CultureInfo.CurrentCulture, Get(nameof(TextTooLong)), maximum);

    public static string TooManySteps(int maximum) =>
        string.Format(CultureInfo.CurrentCulture, Get(nameof(TooManySteps)), maximum);

    private static string Get(string name) =>
        (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja" ? Japanese : English)
            .GetString(name, CultureInfo.InvariantCulture)
        ?? throw new MissingManifestResourceException($"文字列がありません: {name}");
}
