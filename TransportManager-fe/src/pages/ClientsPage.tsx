import { useQuery } from "@tanstack/react-query";
import { CircleCheck, CircleMinus, Pencil, Plus } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import {
  clientQueryKeys,
  getClients,
  type Client,
  type ClientListParams,
  type ClientSort,
  type ClientStatusFilter,
} from "../api/clients";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import { CardList, type RecordCard } from "../components/CardList";
import { ClientStatusDialog } from "../components/ClientStatusDialog";
import { CreateClientDialog } from "../components/CreateClientDialog";
import { EditClientDialog } from "../components/EditClientDialog";
import { EmptyState } from "../components/EmptyState";
import { FilterBox, type FilterSummaryPart } from "../components/FilterBox";
import { ListPager } from "../components/ListPager";
import { RuleBlockedButton } from "../components/RuleBlockedButton";
import { SearchField } from "../components/SearchField";
import { StatusPill } from "../components/StatusPill";
import { StatusSwitch } from "../components/StatusSwitch";
import { useAuth } from "../context/AuthContextDefinition";
import { defaultStatusSwitchLabels } from "../utils/statusSwitchLabels";
import { useHeldHeight } from "../utils/useHeldHeight";
import { useNarrowLayout } from "../utils/useNarrowLayout";

const sortOptions: { value: ClientSort; label: string }[] = [
  { value: "name", label: "Naziv" },
  { value: "city", label: "Grad" },
];

type Filters = {
  status: ClientStatusFilter;
  search: string;
  sort: ClientSort;
};

const defaultFilters: Filters = { status: "active", search: "", sort: "name" };

/** Status and sort are always sent; the search only when it narrows the list, as on the other lists. */
function toParams(filters: Filters, page: number): ClientListParams {
  const params: ClientListParams = { page, status: filters.status, sort: filters.sort };
  if (filters.search !== "") {
    params.search = filters.search;
  }
  return params;
}

/**
 * The filter bar of the client list. Choices apply as soon as they change; the search text applies
 * on `Pretraži` or Enter and with every choice change (docs/DESIGN.md, "List search").
 */
function ClientFilters({ filters, onChange }: { filters: Filters; onChange: (filters: Filters) => void }) {
  const { register, handleSubmit, getValues } = useForm<{ search: string }>({ defaultValues: { search: filters.search } });

  // Every change applies the text currently in the search field, so the list always matches
  // what the controls show; typing alone still sends nothing.
  function apply(change: Partial<Filters>) {
    onChange({ ...filters, ...change, search: getValues("search").trim() });
  }

  const summary: FilterSummaryPart[] = [
    { text: defaultStatusSwitchLabels[filters.status], counted: filters.status !== defaultFilters.status },
  ];

  return (
    <FilterBox summary={summary} appliedSearch={filters.search} onSubmit={handleSubmit(() => apply({}))}>
      <div className="filter-bar__field filter-bar__status">
        <span className="filter-bar__label" id="client-status-label">Status</span>
        <StatusSwitch
          value={filters.status}
          labelId="client-status-label"
          onChange={(status: ClientStatusFilter) => apply({ status })}
        />
      </div>
      <div className="filter-bar__field">
        <label htmlFor="client-sort" className="filter-bar__label">Sortiranje</label>
        <select id="client-sort" value={filters.sort} onChange={(event) => apply({ sort: event.target.value as ClientSort })}>
          {sortOptions.map((option) => (
            <option key={option.value} value={option.value}>{option.label}</option>
          ))}
        </select>
      </div>
      <SearchField id="client-search" placeholder="Naziv, grad ili PIB" registration={register("search")} />
    </FilterBox>
  );
}

/** Why `Izmeni` is blocked on an inactive client (docs/DESIGN.md, "Client and city pages"). */
const inactiveClientExplanation = "Neaktivan klijent se ne može menjati.";

/** What the actions of a client open; absent for a role that can never change clients. */
type ClientActionHandlers = {
  onEdit: (client: Client) => void;
  /** Absent for a role that can never deactivate or reactivate (everyone but an administrator). */
  onChangeStatus?: (client: Client) => void;
};

/**
 * The actions of one client, the same on its table row and its card: `Izmeni`, blocked with its
 * reason on an inactive client, and for an administrator the status action as a button (docs/DESIGN.md,
 * "Single row action as a button"). `idPrefix` keeps a card's bubble ids apart from the row's.
 */
function ClientActions({ client, idPrefix, actions }: { client: Client; idPrefix: string; actions: ClientActionHandlers }) {
  const { onEdit, onChangeStatus } = actions;
  // A client is a company, not a person, so the icons are the vehicles' ones.
  const StatusIcon = client.isActive ? CircleMinus : CircleCheck;
  return (
    <>
      <RuleBlockedButton
        className="secondary"
        blockedReason={client.isActive ? null : inactiveClientExplanation}
        reasonId={`${idPrefix}client-edit-disabled-${client.id}`}
        ariaLabel={`Izmeni podatke klijenta ${client.name}`}
        onClick={() => onEdit(client)}
      >
        <Pencil aria-hidden="true" />
        Izmeni
      </RuleBlockedButton>
      {/* One button for both states, so it keeps focus when the dialog's success changes its label. */}
      {onChangeStatus && (
        <button
          type="button"
          className="secondary"
          onClick={(event) => {
            // Safari does not focus a pressed button; the dialog returns focus to what had it.
            event.currentTarget.focus({ preventScroll: true });
            onChangeStatus(client);
          }}
        >
          <StatusIcon aria-hidden="true" />
          {client.isActive ? "Deaktiviraj" : "Ponovo aktiviraj"}
        </button>
      )}
    </>
  );
}

/**
 * The card of one client in the narrow layout: the name with the state pill, the city, the tax
 * number, and the actions (none for a role that can never change clients). An inactive client's card
 * is muted, as an inactive driver's is.
 */
function clientCard(client: Client, actions?: ClientActionHandlers): RecordCard {
  return {
    heading: client.name,
    trailing: <StatusPill isActive={client.isActive} />,
    middle: (
      <dl className="record-facts">
        <div><dt>Grad</dt><dd>{client.city}</dd></div>
        <div><dt>PIB</dt><dd>{client.taxNumber}</dd></div>
      </dl>
    ),
    actions: actions ? <ClientActions client={client} idPrefix="card-" actions={actions} /> : undefined,
    className: client.isActive ? undefined : "client-card--inactive",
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
  const [filters, setFilters] = useState(defaultFilters);
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<Client | null>(null);
  const [changingStatus, setChangingStatus] = useState<Client | null>(null);
  const narrow = useNarrowLayout();
  // A viewer can never change clients, so the buttons are hidden; the API enforces the same rule.
  const role = useAuth().session?.role;
  const canChangeClients = role === "Operator" || role === "Administrator";
  // Only an administrator deactivates and reactivates; for an operator the button is hidden, not blocked.
  const actions: ClientActionHandlers | undefined = canChangeClients
    ? { onEdit: setEditing, onChangeStatus: role === "Administrator" ? setChangingStatus : undefined }
    : undefined;
  const params = toParams(filters, page);
  const clients = useQuery({
    queryKey: [...clientQueryKeys.list, params],
    queryFn: () => getClients(params),
    retry: false,
  });

  function changeFilters(next: Filters) {
    // Any change starts again from the first page of the new result.
    setFilters(next);
    setPage(1);
  }
  const list = clients.data;
  // While a new read has no answer yet, the list area keeps its height, so the panel does not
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
        {editing !== null && (
          <EditClientDialog key={editing.id} client={editing} onClose={() => setEditing(null)} />
        )}
        {changingStatus !== null && (
          <ClientStatusDialog key={changingStatus.id} client={changingStatus} onClose={() => setChangingStatus(null)} />
        )}
        <div className="list-panel">
          <ClientFilters filters={filters} onChange={changeFilters} />
          <div className="list-panel__body" ref={listBody}>
            {clients.isPending && <p className="list-panel__status">Učitavanje klijenata...</p>}
            {clients.isError && <ListFailure error={clients.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema klijenata za prikaz." />
                ) : narrow ? (
                  <CardList
                    items={list.items}
                    getKey={(client) => String(client.id)}
                    renderCard={(client) => clientCard(client, actions)}
                  />
                ) : (
                  <div className="table-scroll">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col">Naziv</th>
                          <th scope="col">Grad</th>
                          <th scope="col">PIB</th>
                          <th scope="col">Status</th>
                          {/* Hidden for a viewer, so the list has no empty column. */}
                          {canChangeClients && <th scope="col" className="data-table__actions">Radnje</th>}
                        </tr>
                      </thead>
                      <tbody>
                        {list.items.map((client) => (
                          <tr key={client.id} className={client.isActive ? undefined : "users-table__row--inactive"}>
                            <td>{client.name}</td>
                            <td>{client.city}</td>
                            <td>{client.taxNumber}</td>
                            <td><StatusPill isActive={client.isActive} /></td>
                            {actions && (
                              <td className="data-table__actions">
                                <ClientActions client={client} idPrefix="" actions={actions} />
                              </td>
                            )}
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
