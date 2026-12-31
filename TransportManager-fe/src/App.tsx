import { Navigate, Route, Routes } from "react-router-dom";
import { DialogLayerProvider } from "./components/DialogLayer";
import { TemporaryPasswordProvider } from "./context/TemporaryPasswordContext";
import { AppLayout } from "./layouts/AppLayout";
import { CitiesPage } from "./pages/CitiesPage";
import { ClientsPage } from "./pages/ClientsPage";
import { DriversPage } from "./pages/DriversPage";
import { LoginPage } from "./pages/LoginPage";
import { PasswordChangePage } from "./pages/PasswordChangePage";
import { PasswordChangeRequiredPage } from "./pages/PasswordChangeRequiredPage";
import { PrivateHomePage } from "./pages/PrivateHomePage";
import { UsersPage } from "./pages/UsersPage";
import { VehiclesPage } from "./pages/VehiclesPage";
import { AdministratorRoute, NormalSessionRoute, RestrictedSessionRoute } from "./routes/AuthRoutes";

export function App() {
  return (
    // The dialog layer and the one-time password dialog's state sit above the routes, so
    // navigation cannot close it; the dialog itself renders into the current screen's layer.
    <DialogLayerProvider>
      <TemporaryPasswordProvider>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route element={<NormalSessionRoute />}>
            <Route element={<AppLayout />}>
              <Route path="/" element={<PrivateHomePage />} />
              <Route path="/lozinka" element={<PasswordChangePage />} />
              <Route path="/vozaci" element={<DriversPage />} />
              <Route path="/vozila" element={<VehiclesPage />} />
              <Route path="/klijenti" element={<ClientsPage />} />
              <Route path="/gradovi" element={<CitiesPage />} />
              <Route element={<AdministratorRoute />}>
                <Route path="/korisnici" element={<UsersPage />} />
              </Route>
            </Route>
          </Route>
          <Route element={<RestrictedSessionRoute />}>
            <Route path="/promena-lozinke" element={<PasswordChangeRequiredPage />} />
          </Route>
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </TemporaryPasswordProvider>
    </DialogLayerProvider>
  );
}
