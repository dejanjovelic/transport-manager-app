import { QueryClient } from "@tanstack/react-query";

// Failed requests are never repeated automatically: reads are retried only through the
// explicit connection-problem retry, and mutations are resubmitted only by the user.
export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: { retry: false, refetchOnReconnect: false },
      mutations: { retry: false },
    },
  });
}
