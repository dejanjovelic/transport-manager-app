import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { cityQueryKeys, createCity } from "../api/cities";
import { countriesQueryKey, getCountries } from "../api/countries";
import { isUnauthorized } from "../api/requestFailure";
import { usePopUps } from "../context/PopUpContextDefinition";
import { cityFieldNames, defaultCountryCode, emptyCityForm, type CityForm } from "../utils/cityForm";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { CityFormFields } from "./CityFormFields";
import { Dialog } from "./Dialog";

const genericFailureMessage = "Grad nije sačuvan. Pokušajte ponovo.";
const countriesFailureMessage = "Lista država trenutno nije dostupna.";

export function CreateCityDialog({ onClose }: { onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "city", staleQueryKeys: [cityQueryKeys.all] });
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const countries = useQuery({
    queryKey: countriesQueryKey,
    queryFn: getCountries,
    retry: false,
    // Countries do not change while the application runs.
    refetchOnWindowFocus: false,
  });
  const {
    register,
    handleSubmit,
    setError,
    setValue,
    formState: { errors, isSubmitting },
  } = useForm<CityForm>({ defaultValues: emptyCityForm });

  // Serbia can be chosen only once its option exists. The identifier stays the same when the list
  // is read again, so this never replaces a country the user has chosen.
  const defaultCountryId = countries.data?.find((country) => country.code === defaultCountryCode)?.id;
  useEffect(() => {
    if (defaultCountryId !== undefined) {
      setValue("countryId", String(defaultCountryId));
    }
  }, [defaultCountryId, setValue]);

  const onSubmit = async (values: CityForm) => {
    setFormMessages([]);
    try {
      const created = await createCity({
        name: values.name,
        postalCode: values.postalCode,
        countryId: Number(values.countryId),
      });
      outcome.succeeded();
      // The list is read again, so the new city appears in its sorted position.
      void queryClient.invalidateQueries({ queryKey: cityQueryKeys.list });
      popUps.show(`Grad ${created.name} (${created.postalCode}, ${created.country.name}) je dodat.`);
      onClose();
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if ((cityFieldNames as string[]).includes(key)) {
              setError(key as FieldPath<CityForm>, { type: "server", message: fieldErrors.join(" ") });
            } else {
              form.push(genericFailureMessage);
            }
          }
          break;
        case "rejection":
          // Also a repeated city: it concerns all three fields, so no single field shows it.
          form.push(failure.message);
          break;
        case "unauthorized":
          // A confirmed session loss: the session is cleared centrally.
          return;
        case "other":
          form.push(genericFailureMessage);
          break;
        default:
          break;
      }
      setFormMessages([...new Set([...form, ...messages])]);
    }
  };

  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog title="Novi grad" variant="panel" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <CityFormFields idPrefix="create-city" countries={countries.data} register={register} errors={errors} />
        {countries.isPending && <p className="field-hint">Učitavanje država...</p>}
        {countries.isError && !countries.data && !isUnauthorized(countries.error) && (
          <p className="alert" role="alert">{countriesFailureMessage}</p>
        )}

        {formMessages.length > 0 && (
          <div className="alert" role="alert">
            {formMessages.map((message) => <p key={message}>{message}</p>)}
          </div>
        )}

        <div className="dialog-actions">
          <button type="button" className="secondary" disabled={isSubmitting} onClick={onClose}>
            Otkaži
          </button>
          <button type="submit" disabled={isSubmitting}>
            <ButtonLabel label="Sačuvaj" alternative="Čuvanje…" showAlternative={isSubmitting} />
          </button>
        </div>
      </form>
    </Dialog>
  );
}
