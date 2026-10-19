import { QueryClientProvider } from "@tanstack/react-query";
import { render } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { App } from "../App";
import { createQueryClient } from "../api/queryClient";
import { AuthProvider } from "../context/AuthContext";

export function renderApp(route: string) {
  // The same configuration as the application, so tests exercise the real retry rules.
  const queryClient = createQueryClient();

  const result = render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>
    </QueryClientProvider>,
  );

  return { ...result, queryClient };
}
