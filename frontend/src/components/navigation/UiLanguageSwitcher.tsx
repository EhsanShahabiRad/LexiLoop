import { useTranslation } from "react-i18next";
import {
  supportedUiLanguages,
  uiLanguageLabels,
  type SupportedUiLanguage,
} from "../../i18n";

export function UiLanguageSwitcher() {
  const { i18n, t } = useTranslation();

  return (
    <label className="ui-language-switcher">
      <span>{t("nav.uiLanguage")}</span>
      <select
        aria-label={t("nav.uiLanguage")}
        value={i18n.resolvedLanguage ?? i18n.language}
        onChange={(event) =>
          void i18n.changeLanguage(event.target.value as SupportedUiLanguage)
        }
      >
        {supportedUiLanguages.map((language) => (
          <option key={language} value={language}>
            {uiLanguageLabels[language]}
          </option>
        ))}
      </select>
    </label>
  );
}
