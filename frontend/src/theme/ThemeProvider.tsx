import {
  createContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { baseThemeTokens } from "./tokens/baseTokens";
import { paletteDefinitions } from "./themes/palettes";
import {
  defaultThemeMode,
  defaultThemePalette,
  isThemeMode,
  isThemePalette,
  resolveThemeMode,
  systemThemeQuery,
  themeModeStorageKey,
  themePaletteStorageKey,
  type ResolvedThemeMode,
  type ThemeMode,
  type ThemePalette,
} from "./theme";

type ThemeContextValue = {
  palette: ThemePalette;
  mode: ThemeMode;
  resolvedMode: ResolvedThemeMode;
  setPalette: (palette: ThemePalette) => void;
  setMode: (mode: ThemeMode) => void;
};

export const ThemeContext = createContext<ThemeContextValue | null>(null);

type ThemeProviderProps = {
  children: ReactNode;
};

export function ThemeProvider({ children }: ThemeProviderProps) {
  const [palette, setPaletteState] = useState<ThemePalette>(() =>
    readStoredPalette(),
  );
  const [mode, setModeState] = useState<ThemeMode>(() => readStoredMode());
  const [systemMode, setSystemMode] = useState<ResolvedThemeMode>(() =>
    getSystemMode(),
  );

  const resolvedMode = resolveThemeMode(mode, systemMode === "dark");

  useEffect(() => {
    const mediaQuery = window.matchMedia(systemThemeQuery);

    function handleSystemThemeChange(event: MediaQueryListEvent) {
      setSystemMode(event.matches ? "dark" : "light");
    }

    setSystemMode(mediaQuery.matches ? "dark" : "light");
    mediaQuery.addEventListener("change", handleSystemThemeChange);

    return () =>
      mediaQuery.removeEventListener("change", handleSystemThemeChange);
  }, []);

  useEffect(() => {
    applyTheme(palette, mode, resolvedMode);
  }, [mode, palette, resolvedMode]);

  const value = useMemo<ThemeContextValue>(
    () => ({
      palette,
      mode,
      resolvedMode,
      setPalette: (nextPalette) => {
        setPaletteState(nextPalette);
        localStorage.setItem(themePaletteStorageKey, nextPalette);
      },
      setMode: (nextMode) => {
        setModeState(nextMode);
        localStorage.setItem(themeModeStorageKey, nextMode);
      },
    }),
    [mode, palette, resolvedMode],
  );

  return (
    <ThemeContext.Provider value={value}>{children}</ThemeContext.Provider>
  );
}

function readStoredPalette(): ThemePalette {
  const storedPalette = localStorage.getItem(themePaletteStorageKey);
  return isThemePalette(storedPalette) ? storedPalette : defaultThemePalette;
}

function readStoredMode(): ThemeMode {
  const storedMode = localStorage.getItem(themeModeStorageKey);
  return isThemeMode(storedMode) ? storedMode : defaultThemeMode;
}

function getSystemMode(): ResolvedThemeMode {
  return resolveThemeMode("system", window.matchMedia(systemThemeQuery).matches);
}

function applyTheme(
  palette: ThemePalette,
  mode: ThemeMode,
  resolvedMode: ResolvedThemeMode,
) {
  const root = document.documentElement;
  root.dataset.theme = palette;
  root.dataset.mode = resolvedMode;
  root.dataset.appearanceMode = mode;

  for (const [name, value] of Object.entries(baseThemeTokens)) {
    root.style.setProperty(name, value);
  }

  for (const [name, value] of Object.entries(
    paletteDefinitions[palette][resolvedMode],
  )) {
    root.style.setProperty(name, value);
  }
}
