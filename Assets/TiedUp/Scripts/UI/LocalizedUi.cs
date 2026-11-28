using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

// Presentation only. String tables and fallback are provided by Unity Localization.
internal static class LocalizedUi
{
    public static IFormatProvider FormatProvider
    {
        get
        {
            var locale = LocalizationSettings.SelectedLocaleAsync;
            return locale.IsDone && locale.Status == AsyncOperationStatus.Succeeded
                ? locale.Result?.Formatter ?? CultureInfo.GetCultureInfo("en-GB")
                : CultureInfo.GetCultureInfo("en-GB");
        }
    }

    public static string Text(string table, string key, params object[] namedArguments)
    {
        var initialization = LocalizationSettings.InitializationOperation;
        if (!initialization.IsDone || initialization.Status != AsyncOperationStatus.Succeeded)
            return "";

        if (namedArguments.Length == 0)
            return LocalizationSettings.StringDatabase.GetLocalizedString(table, key);

        var arguments = new Dictionary<string, object>(namedArguments.Length / 2);
        for (int i = 0; i < namedArguments.Length; i += 2)
        {
            object value = namedArguments[i + 1];
            arguments.Add((string)namedArguments[i], value is Func<string> render ? render() : value);
        }
        return LocalizationSettings.StringDatabase.GetLocalizedString(table, key, new object[] { arguments });
    }
}
