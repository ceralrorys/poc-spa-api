import { useState } from "react";
import { useMsal, AuthenticatedTemplate, UnauthenticatedTemplate } from "@azure/msal-react";
import { InteractionRequiredAuthError, InteractionStatus } from "@azure/msal-browser";
import { loginRequest, apiRequest } from "./authConfig";

export default function App() {
  const { instance, inProgress } = useMsal();
  const [token, setToken] = useState("");
  const [tasks, setTasks] = useState([]);
  const [authError, setAuthError] = useState("");

  const callApi = async () => {
    try {
      const result = await instance.acquireTokenSilent(apiRequest);
      const response = await fetch("http://localhost:5258/tasks", {
        headers: { Authorization: `Bearer ${result.accessToken}` },
      });
      setTasks(await response.json());
    } catch (error) {
      if (error instanceof InteractionRequiredAuthError) {
        const result = await instance.acquireTokenPopup(apiRequest);
        const response = await fetch("http://localhost:5258/tasks", {
          headers: { Authorization: `Bearer ${result.accessToken}` },
        });
        setTasks(await response.json());
      } else {
        console.error(error);
      }
    }
  };
    
  return (
    <div style={{ padding: 24, fontFamily: "system-ui" }}>
      {authError && <p style={{ color: "crimson" }}>{authError}</p>}

      <UnauthenticatedTemplate>
        <button
          disabled={inProgress !== InteractionStatus.None}
          onClick={() => {
            setAuthError("");
            instance
              .loginPopup(loginRequest)
              .then((result) => instance.setActiveAccount(result.account))
              .catch((error) => setAuthError(error.message));
          }}
        >
          Sign in
        </button>
      </UnauthenticatedTemplate>

      <AuthenticatedTemplate>
        <p>Signed in as {instance.getActiveAccount()?.username}</p>
        <button
          disabled={inProgress !== InteractionStatus.None}
          onClick={() => {
            setAuthError("");
            instance.logoutPopup().catch((error) => setAuthError(error.message));
          }}
        >
          Sign out
        </button>
        <button onClick={callApi} style={{ marginLeft: 8 }}>Load tasks</button>
          <ul>
            {tasks.map((t) => <li key={t.id}>{t.title}</li>)}
          </ul>
      </AuthenticatedTemplate>
    </div>
  );
}