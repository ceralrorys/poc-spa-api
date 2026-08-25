import { useState } from "react";
import { useMsal, AuthenticatedTemplate, UnauthenticatedTemplate } from "@azure/msal-react";
import { InteractionRequiredAuthError, InteractionStatus } from "@azure/msal-browser";
import { loginRequest, apiRequest, breakfastRequest, adoRequest } from "./authConfig";

export default function App() {
  const { instance, inProgress } = useMsal();
  const [token, setToken] = useState("");
  const [tasks, setTasks] = useState([]);
  const [breakfast, setBreakfast] = useState([]);
  const [projects, setProjects] = useState([]);
  const [authError, setAuthError] = useState("");

  // Acquire an access token for the given scope (silent first, popup as a
  // fallback when interaction is required), call the endpoint, and hand the
  // JSON to setItems.
  const callApi = async (tokenRequest, url, setItems) => {
    try {
      let result;
      try {
        result = await instance.acquireTokenSilent(tokenRequest);
      } catch (error) {
        if (error instanceof InteractionRequiredAuthError) {
          result = await instance.acquireTokenPopup(tokenRequest);
        } else {
          throw error;
        }
      }
      const response = await fetch(url, {
        headers: { Authorization: `Bearer ${result.accessToken}` },
      });
      setItems(await response.json());
    } catch (error) {
      console.error(error);
      setAuthError(error.message);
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
        <button
          onClick={() => callApi(apiRequest, "http://localhost:5258/tasks", setTasks)}
          style={{ marginLeft: 8 }}
        >
          Load tasks
        </button>
        <button
          onClick={() => callApi(breakfastRequest, "http://localhost:5258/breakfast-list", setBreakfast)}
          style={{ marginLeft: 8 }}
        >
          Load breakfast
        </button>
        <button
          // The ADO REST API returns { count, value: [...] }, so unwrap .value.
          onClick={() => callApi(adoRequest, "http://localhost:5258/ado/projects", (json) => setProjects(json.value ?? []))}
          style={{ marginLeft: 8 }}
        >
          Load ADO projects
        </button>
          <ul>
            {tasks.map((t) => <li key={t.id}>{t.title}</li>)}
          </ul>
          <ul>
            {breakfast.map((b) => <li key={b.id}>{b.title}</li>)}
          </ul>
          <ul>
            {projects.map((p) => <li key={p.id}>{p.name}</li>)}
          </ul>
      </AuthenticatedTemplate>
    </div>
  );
}