import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { clientQueryKeys, getClients, type Client } from "../api/clients";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import { CardList, type RecordCard } from "../components/CardList";
import { CreateClientDialog } from "../components/CreateClientDialog";
import { EmptyState } from "../components/EmptyState";
import { ListPager } from "../components/ListPager";
import { StatusPill } from "../components/StatusPill";
import { useAuth } from "../context/AuthContextDefinition";
import { useHeldHeight } from "../utils/useHeldHeight";
import { useNarrowLayout } from "../utils/useNarrowLayout";

/** The card of one client in the narrow layout: the name with the state pill, the city, and the tax number. */
function clientCard(client: Client): RecordCard {
  return {
    heading: client.name,
    trailing: <StatusPill isActive={client.isActive} />,
    middle: (
      <dl className="record-facts">
        <div><dt>Grad</dt><dd>{client.city}</dd></div>
        <div><dt>PIB</dt><dd>{client.taxNumber}</dd></div>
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
  return <p className="alert" role="alert">Lista klijenata trenutno nije dostupna.</p>;
}

export function ClientsPage() {
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const narrow = useNarrowLayout();
  // A viewer can never add clients, so the button is hidden; the API enforces the same rule.
  const role = useAuth().session?.role;
  const canChangeClients = role === "Operator" || role === "Administrator";
  const params = { page };
  const clients = useQuery({
    queryKey: [...clientQueryKeys.list, params],
    queryFn: () => getClients(params),
    retry: false,
  });
  const list = clients.data;
  // While a new page has no answer yet, the list area keeps its height, so the panel does not
  // shrink and grow again; a failure or the new list releases it.
  const listBody = useHeldHeight<HTMLDivElement>(clients.isPending);

  return (
    <main className="private-page users-page">
      <section>
        <div className="page-head">
          <h1>Klijenti</h1>
          {canChangeClients && (
            <button
              type="button"
              onClick={(event) => {
                // Safari does not focus a pressed button; the dialog returns focus to what had it.
                event.currentTarget.focus({ preventScroll: true });
                setCreating(true);
              }}
            >
              <Plus aria-hidden="true" />
              Novi klijent
            </button>
          )}
        </div>
        {creating && <CreateClientDialog onClose={() => setCreating(false)} />}
        <div className="list-panel">
          <div className="list-panel__body" ref={listBody}>
            {clients.isPending && <p className="list-panel__status">Učitavanje klijenata...</p>}
            {clients.isError && <ListFailure error={clients.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema klijenata za prikaz." />
                ) : narrow ? (
                  <CardList items={list.items} getKey={(client) => String(client.id)} renderCard={clientCard} />
                ) : (
                  <div className="table-scroll">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col">Naziv</th>
                          <th scope="col">Grad</th>
                          <th scope="col">PIB</th>
                          <th scope="col">Status</th>
                        </tr>
                      </thead>
                      <tbody>
                        {list.items.map((client) => (
                          <tr key={client.id}>
                            <td>{client.name}</td>
                            <td>{client.city}</td>
                            <td>{client.taxNumber}</td>
                            <td><StatusPill isActive={client.isActive} /></td>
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
