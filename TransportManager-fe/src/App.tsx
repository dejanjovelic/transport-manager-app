import { Navigate, Route, Routes } from "react-router-dom";
import { TemporaryPasswordProvider } from "./context/TemporaryPasswordContext";
import { LoginPage } from "./pages/LoginPage";
import { PasswordChangePage } from "./pages/PasswordChangePage";
import { PasswordChangeRequiredPage } from "./pages/PasswordChangeRequiredPage";
import { PrivateHomePage } from "./pages/PrivateHomePage";
import { UsersPage } from "./pages/UsersPage";
import { AdministratorRoute, NormalSessionRoute, RestrictedSessionRoute } from "./routes/AuthRoutes";

export function App() {
  return (
    // The one-time password dialog sits above the routes, so navigation cannot close it.
    <TemporaryPasswordProvider>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route element={<NormalSessionRoute />}>
          <Route path="/" element={<PrivateHomePage />} />
          <Route path="/lozinka" element={<PasswordChangePage />} />
          <Route element={<AdministratorRoute />}>
            <Route path="/korisnici" element={<UsersPage />} />
          </Route>
        </Route>
        <Route element={<RestrictedSessionRoute />}>
          <Route path="/promena-lozinke" element={<PasswordChangeRequiredPage />} />
        </Route>
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </TemporaryPasswordProvider>
  );
}
