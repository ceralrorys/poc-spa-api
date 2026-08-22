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

const msalInstance = new PublicClientApplication(msalConfig);
await msalInstance.initialize();

const accounts = msalInstance.getAllAccounts();
if (accounts.length > 0) {
  msalInstance.setActiveAccount(accounts[0]);
}

msalInstance.addEventCallback((event) => {
  if (event.eventType === EventType.LOGIN_SUCCESS && event.payload.account) {
    msalInstance.setActiveAccount(event.payload.account);
  }
});

ReactDOM.createRoot(document.getElementById("root")).render(
  <MsalProvider instance={msalInstance}>
    <App />
  </MsalProvider>
);