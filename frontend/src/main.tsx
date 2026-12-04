import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { AuthGate } from "./features/auth/AuthGate";
import "./i18n";
import "./styles.css";
import { ThemeProvider } from "./theme";

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <ThemeProvider>
      <AuthGate />
    </ThemeProvider>
  </StrictMode>
);
