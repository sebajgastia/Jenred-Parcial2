using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

[RequireComponent(typeof(TMP_Dropdown))]
// dropdown para cambiar el idioma
public sealed class LanguageDropdown : MonoBehaviour
{
    private const string LocalePreferenceKey = "selected-locale";
    private static readonly string[] LocaleCodes = { "en-GB", "es-AR" };
    private static readonly string[] LocaleNames = { "English (UK)", "Español (Argentina)" };
    private readonly List<Locale> options = new List<Locale>();
    private TMP_Dropdown dropdown;
    private Coroutine initialization;

    private void OnEnable()
    {
        dropdown = GetComponent<TMP_Dropdown>();
        dropdown.interactable = false;
        initialization = StartCoroutine(Initialize());
    }

    // espera a que cargue la localizacion antes de llenar las opciones
    private IEnumerator Initialize()
    {
        var operation = LocalizationSettings.InitializationOperation;
        yield return operation;
        if (operation.Status != UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded)
        {
            Debug.LogWarning("Could not initialise the language dropdown.", this);
            yield break;
        }

        options.Clear();
        var labels = new List<string>();
        for (int i = 0; i < LocaleCodes.Length; i++)
        {
            Locale locale = LocalizationSettings.AvailableLocales.GetLocale(LocaleCodes[i]);
            if (locale == null || locale.Identifier.Code != LocaleCodes[i]) continue;
            options.Add(locale);
            labels.Add(LocaleNames[i]);
        }

        dropdown.ClearOptions();
        dropdown.AddOptions(labels);
        dropdown.onValueChanged.AddListener(SelectLocale);
        LocalizationSettings.SelectedLocaleChanged += RefreshSelection;
        RefreshSelection(LocalizationSettings.SelectedLocale);
        dropdown.interactable = options.Count > 1;
        initialization = null;
    }

    private void OnDisable()
    {
        if (initialization != null) StopCoroutine(initialization);
        initialization = null;
        dropdown.onValueChanged.RemoveListener(SelectLocale);
        LocalizationSettings.SelectedLocaleChanged -= RefreshSelection;
    }

    private void SelectLocale(int index)
    {
        if (index < 0 || index >= options.Count) return;

        Locale locale = options[index];
        LocalizationSettings.SelectedLocale = locale;
        PlayerPrefs.SetString(LocalePreferenceKey, locale.Identifier.Code);
        PlayerPrefs.Save();
    }

    private void RefreshSelection(Locale locale)
    {
        if (locale == null) return;
        int index = options.FindIndex(option => option.Identifier == locale.Identifier);
        if (index >= 0) dropdown.SetValueWithoutNotify(index);
    }
}
