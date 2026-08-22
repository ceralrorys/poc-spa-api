import React from "react";
import ReactDOM from "react-dom/client";
import { PublicClientApplication, EventType } from "@azure/msal-browser";
import { broadcastResponseToMainFrame } from "@azure/msal-browser/redirect-bridge";
import { MsalProvider } from "@azure/msal-react";
import { msalConfig } from "./authConfig";
import App from "./App";

// When this page is the popup/redirect target of a login, hand the response
// back to the opener via BroadcastChannel and close. On a normal page load
// there's no response in the URL, so this throws and we just continue.
try {
  await broadcastResponseToMainFrame();
} catch {
  // not a redirect-bridge response, proceed with normal app bootstrap
}

// A popup closed mid-login (or a dev-server reload while one was open) can
// leave MSAL's "interaction in progress" flag stuck in sessionStorage, since
// nothing ever clears it once this page context is gone. Reaching this line
// means no interaction is actually running in this tab, so drop any stale
// flag before it blocks the next sign-in attempt with interaction_in_progress.
try {
  window.sessionStorage.removeItem("msal.interaction.status");
} catch {
  // sessionStorage unavailable, nothing to clear
}

const msalInstance = new PublicClientApplication(msalConfig);
await msalInstance.initialize();

const accounts = msalInstance.getAllAccounts();
console.log("MSAL accounts:", accounts);
if (accounts.length > 0) {
  msalInstance.setActiveAccount(accounts[0]);
}

msalInstance.addEventCallback((event) => {
  if (event.eventType === EventType.LOGIN_SUCCESS && event.payload.account) {
    msalInstance.setActiveAccount(event.payload.account);
    console.log("MSAL accounts after login:", msalInstance.getAllAccounts());
  }
});

ReactDOM.createRoot(document.getElementById("root")).render(
  <MsalProvider instance={msalInstance}>
    <App />
  </MsalProvider>
);