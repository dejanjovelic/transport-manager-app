import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, renderHook } from "@testing-library/react";
import { AxiosError, AxiosHeaders, type InternalAxiosRequestConfig } from "axios";
import { createElement, type ReactNode } from "react";
import { describe, expect, it } from "vitest";
import { useVehicleDriverWriteOutcome } from "./useVehicleDriverWriteOutcome";
import type { VehicleDriverRecord } from "./vehicleDriverWriteFailure";

const config = { headers: new AxiosHeaders() } as InternalAxiosRequestConfig;
const busyMessage = "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.";

// The agreed texts, written out so a changed constant cannot pass unnoticed.
const unknownOutcome = {
  vehicle:
    "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.",
  driver:
    "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozača u listi pre ponovnog pokušaja.",
  client:
    "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje klijenta u listi pre ponovnog pokušaja.",
  city:
    "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje grada u listi pre ponovnog pokušaja.",
};
const rememberedHint = {
  vehicle: "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozila u listi.",
  driver: "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozača u listi.",
  client: "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje klijenta u listi.",
  city: "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje grada u listi.",
};
const rememberedCodes = [
  "VEHICLE_PLATE_TAKEN",
  "VEHICLE_VERSION_CONFLICT",
  "DRIVER_VERSION_CONFLICT",
  "CLIENT_VERSION_CONFLICT",
  "VEHICLE_ALREADY_INACTIVE",
  "VEHICLE_ALREADY_ACTIVE",
  "DRIVER_ALREADY_INACTIVE",
  "DRIVER_ALREADY_ACTIVE",
  "CLIENT_ALREADY_INACTIVE",
  "CLIENT_ALREADY_ACTIVE",
  "CLIENT_NAME_TAKEN",
  "CLIENT_TAX_NUMBER_TAKEN",
  "CITY_TAKEN",
];

function failure(status: number, data: unknown = "") {
  return new AxiosError("failed", AxiosError.ERR_BAD_RESPONSE, config, undefined, {
    status,
    statusText: "",
    data,
    headers: new AxiosHeaders(),
    config,
  });
}

const networkError = new AxiosError("Network Error", AxiosError.ERR_NETWORK, config);
const rejection = (code: string) => failure(400, { code, message: "poruka" });

function setup(record: VehicleDriverRecord) {
  const queryClient = new QueryClient();
  queryClient.setQueryData(["drivers", "list", { page: 1 }], { items: [] });
  queryClient.setQueryData(["users", "list", { page: 1 }], { items: [] });
  const wrapper = ({ children }: { children: ReactNode }) =>
    createElement(QueryClientProvider, { client: queryClient }, children);
  const { result } = renderHook(
    () => useVehicleDriverWriteOutcome({ record, staleQueryKeys: [["drivers"]] }),
    { wrapper },
  );
  return { result, queryClient };
}

describe("useVehicleDriverWriteOutcome", () => {
  it.each<VehicleDriverRecord>(["vehicle", "driver", "client", "city"])(
    "shows the %s unknown-outcome text and marks only the given queries stale",
    (record) => {
      const { result, queryClient } = setup(record);

      let handled!: ReturnType<typeof result.current.failed>;
      act(() => {
        handled = result.current.failed(networkError);
      });

      expect(handled.failure).toEqual({ kind: "unknownOutcome" });
      expect(handled.formMessages).toEqual([unknownOutcome[record]]);
      expect(queryClient.getQueryState(["drivers", "list", { page: 1 }])?.isInvalidated).toBe(true);
      expect(queryClient.getQueryState(["users", "list", { page: 1 }])?.isInvalidated).toBe(false);
    },
  );

  it("shows the DATABASE_BUSY message without the unknown-outcome text and marks nothing stale", () => {
    const { result, queryClient } = setup("driver");

    const handled = result.current.failed(failure(503, { code: "DATABASE_BUSY", message: busyMessage }));

    expect(handled.failure).toEqual({ kind: "databaseBusy", message: busyMessage });
    expect(handled.formMessages).toEqual([busyMessage]);
    expect(queryClient.getQueryState(["drivers", "list", { page: 1 }])?.isInvalidated).toBe(false);
  });

  it.each(rememberedCodes.flatMap((code) => (["vehicle", "driver", "client", "city"] as const).map((record) => [code, record] as const)))(
    "adds the remembered-outcome hint to %s after an unknown outcome (%s wording)",
    (code, record) => {
      const { result } = setup(record);

      expect(result.current.failed(rejection(code)).formMessages).toEqual([]);
      result.current.failed(networkError);

      expect(result.current.failed(rejection(code)).formMessages).toEqual([rememberedHint[record]]);
    },
  );

  it("keeps the hint through other replies until a save succeeds", () => {
    const { result } = setup("driver");
    result.current.failed(networkError);
    result.current.failed(failure(503, { code: "DATABASE_BUSY", message: busyMessage }));
    result.current.failed(failure(400, { errors: { firstName: ["x"] } }));
    expect(result.current.failed(rejection("DRIVER_VERSION_CONFLICT")).formMessages).toEqual([rememberedHint.driver]);

    result.current.succeeded();

    expect(result.current.failed(rejection("DRIVER_VERSION_CONFLICT")).formMessages).toEqual([]);
  });

  it.each(["DRIVER_INACTIVE", "CLIENT_INACTIVE", "DRIVER_ALREADY_ASSIGNED", "UNEXPECTED_ERROR", "USERNAME_TAKEN"])(
    "adds no hint to %s, which says nothing about an earlier attempt",
    (code) => {
      const { result } = setup("driver");
      result.current.failed(networkError);

      expect(result.current.failed(rejection(code)).formMessages).toEqual([]);
    },
  );
});
