export const msalConfig = {
  auth: {
    clientId: "ad977a34-7d7d-44c2-8960-1eff6658d4c2",
    authority: "https://login.microsoftonline.com/4b8844ad-0e93-499e-b407-906a087b9b71",
    redirectUri: "http://localhost:5173",
  },
  cache: {
    cacheLocation: "sessionStorage",
  },
  system: {
    // msal-browser can't detect a manually closed popup (browsers block
    // cross-origin popup.closed checks), so it only recovers via this
    // timeout. Keep it short enough that a cancelled sign-in doesn't leave
    // the UI stuck disabled for minutes.
    popupBridgeTimeout: 60000,
    iframeBridgeTimeout: 60000,
  },
};

export const loginRequest = {
  scopes: ["User.Read"],
};

export const apiRequest = {
  scopes: ["api://221f1109-dea1-43f4-b15f-338a9248d7be/Tasks.Read"],
};

export const breakfastRequest = {
  scopes: ["api://221f1109-dea1-43f4-b15f-338a9248d7be/Breakfast.Read"],
};

// Token for our API carrying AzureDevOps.Read. The API then exchanges this
// (On-Behalf-Of) for an Azure DevOps token — the SPA never talks to ADO directly.
export const adoRequest = {
  scopes: ["api://221f1109-dea1-43f4-b15f-338a9248d7be/AzureDevOps.Read"],
};