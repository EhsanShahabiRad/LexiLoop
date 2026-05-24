import i18n from "i18next";
import { initReactI18next } from "react-i18next";
import ar from "./resources/ar.json";
import de from "./resources/de.json";
import en from "./resources/en.json";
import es from "./resources/es.json";
import fa from "./resources/fa.json";
import fr from "./resources/fr.json";
import tr from "./resources/tr.json";

export const supportedUiLanguages = ["en", "de", "es", "fr", "ar", "tr", "fa"] as const;
export type SupportedUiLanguage = (typeof supportedUiLanguages)[number];

export const uiLanguageLabels: Record<SupportedUiLanguage, string> = {
  en: "English",
  de: "Deutsch",
  es: "Español",
  fr: "Français",
  ar: "العربية",
  tr: "Türkçe",
  fa: "فارسی",
};

const languageStorageKey = "lexiloop.uiLanguage";
const defaultLanguage: SupportedUiLanguage = "en";

const resources = {
  en: { translation: en },
  de: { translation: de },
  es: { translation: es },
  fr: { translation: fr },
  ar: { translation: ar },
  tr: { translation: tr },
  fa: { translation: fa },
};

function getInitialLanguage(): SupportedUiLanguage {
  const storedLanguage = localStorage.getItem(languageStorageKey);
  return isSupportedUiLanguage(storedLanguage) ? storedLanguage : defaultLanguage;
}

function isSupportedUiLanguage(value: string | null): value is SupportedUiLanguage {
  return supportedUiLanguages.includes(value as SupportedUiLanguage);
}

export function isRtlLanguage(language: string | null): boolean {
  return language === "ar" || language === "fa";
}

function applyDocumentLanguage(language: string) {
  const nextLanguage = isSupportedUiLanguage(language) ? language : defaultLanguage;
  document.documentElement.lang = nextLanguage;
  document.documentElement.dir = isRtlLanguage(nextLanguage) ? "rtl" : "ltr";
  localStorage.setItem(languageStorageKey, nextLanguage);
}

void i18n.use(initReactI18next).init({
  resources,
  lng: getInitialLanguage(),
  fallbackLng: defaultLanguage,
  interpolation: {
    escapeValue: false,
  },
});

applyDocumentLanguage(i18n.language);
i18n.on("languageChanged", applyDocumentLanguage);

export { i18n };
