import { useTranslation } from "react-i18next";
import {
  themeModes,
  themePalettes,
  useTheme,
  type ThemeMode,
  type ThemePalette,
} from "../../theme";

export function ThemeControls() {
  const { t } = useTranslation();
  const { mode, palette, setMode, setPalette } = useTheme();

  return (
    <div className="theme-controls" aria-label={t("theme.controls")}>
      <label>
        <span>{t("theme.palette")}</span>
        <select
          aria-label={t("theme.palette")}
          value={palette}
          onChange={(event) => setPalette(event.target.value as ThemePalette)}
        >
          {themePalettes.map((themePalette) => (
            <option key={themePalette} value={themePalette}>
              {t(`theme.${themePalette}`)}
            </option>
          ))}
        </select>
      </label>
      <label>
        <span>{t("theme.mode")}</span>
        <select
          aria-label={t("theme.mode")}
          value={mode}
          onChange={(event) => setMode(event.target.value as ThemeMode)}
        >
          {themeModes.map((themeMode) => (
            <option key={themeMode} value={themeMode}>
              {t(`theme.${themeMode}`)}
            </option>
          ))}
        </select>
      </label>
    </div>
  );
}
