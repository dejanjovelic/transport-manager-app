import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { cityQueryKeys, getCities, type City, type CityListParams } from "../api/cities";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import { CardList, type RecordCard } from "../components/CardList";
import { CreateCityDialog } from "../components/CreateCityDialog";
import { EmptyState } from "../components/EmptyState";
import { ListPager } from "../components/ListPager";
import { StatusPill } from "../components/StatusPill";
import { useAuth } from "../context/AuthContextDefinition";
import { useHeldHeight } from "../utils/useHeldHeight";
import { useNarrowLayout } from "../utils/useNarrowLayout";

/** The card of one city in the narrow layout: the name with the state pill, the postal code, and the country. */
function cityCard(city: City): RecordCard {
  return {
    heading: city.name,
    trailing: <StatusPill isActive={city.isActive} />,
    middle: (
      <dl className="record-facts">
        <div><dt>Poštanski broj</dt><dd>{city.postalCode}</dd></div>
        <div><dt>Država</dt><dd>{city.country.name}</dd></div>
      </dl>
    ),
  };
}

function ListFailure({ error }: { error: unknown }) {
  // A 401 is a confirmed session loss handled centrally, and a connectivity failure has its
  // own notice with a retry; neither is a list problem.
  if (isUnauthorized(error) || isConnectivityFailure(error)) {
    return null;
  }
  return <p className="alert" role="alert">Lista gradova trenutno nije dostupna.</p>;
}

export function CitiesPage() {
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const narrow = useNarrowLayout();
  // A viewer can never change cities, so the button is hidden; the API enforces the same rule.
  const role = useAuth().session?.role;
  const canChangeCities = role === "Operator" || role === "Administrator";
  const params: CityListParams = { page };
  const cities = useQuery({
    queryKey: [...cityQueryKeys.list, params],
    queryFn: () => getCities(params),
    retry: false,
  });
  const list = cities.data;
  // While a new read has no answer yet, the list area keeps its height, so the panel does not
  // shrink and grow again; a failure or the new list releases it.
  const listBody = useHeldHeight<HTMLDivElement>(cities.isPending);

  return (
    <main className="private-page users-page">
      <section>
        <div className="page-head">
          <h1>Gradovi</h1>
          {canChangeCities && (
            <button
              type="button"
              onClick={(event) => {
                // Safari does not focus a pressed button; the dialog returns focus to what had it.
                event.currentTarget.focus({ preventScroll: true });
                setCreating(true);
              }}
            >
              <Plus aria-hidden="true" />
              Novi grad
            </button>
          )}
        </div>
        {creating && <CreateCityDialog onClose={() => setCreating(false)} />}
        <div className="list-panel">
          <div className="list-panel__body" ref={listBody}>
            {cities.isPending && <p className="list-panel__status">Učitavanje gradova...</p>}
            {cities.isError && <ListFailure error={cities.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema gradova za prikaz." />
                ) : narrow ? (
                  <CardList items={list.items} getKey={(city) => String(city.id)} renderCard={cityCard} />
                ) : (
                  <div className="table-scroll">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col">Naziv</th>
                          <th scope="col">Poštanski broj</th>
                          <th scope="col">Država</th>
                          <th scope="col">Status</th>
                        </tr>
                      </thead>
                      <tbody>
                        {list.items.map((city) => (
                          <tr key={city.id}>
                            <td>{city.name}</td>
                            <td>{city.postalCode}</td>
                            <td>{city.country.name}</td>
                            <td><StatusPill isActive={city.isActive} /></td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
                <ListPager
                  page={page}
                  totalPages={Number(list.totalPages)}
                  shownCount={list.items.length}
                  totalCount={Number(list.totalCount)}
                  onPageChange={setPage}
                />
              </>
            )}
          </div>
        </div>
      </section>
    </main>
  );
}
