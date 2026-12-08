import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import "../src/i18n";
import "../src/styles.css";
import { user } from "./workspaceFixtures";
import { translationCardsClient } from "./translationCardsFixture";

const client = translationCardsClient();
createRoot(document.getElementById("root")!).render(
  <StrictMode><ThemeProvider><App user={user} client={client} onSignOut={() => {
    document.getElementById("root")!.textContent = "Signed out of fixture preview.";
  }} /></ThemeProvider></StrictMode>,
);
