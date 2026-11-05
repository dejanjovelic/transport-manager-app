import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { getUsers, type UserListItem } from "../api/users";
import { isConnectivityFailure, isForbidden, isUnauthorized } from "../api/requestFailure";

/** The LAN edition permits at most this many active accounts; the API enforces it. */
const maxActiveAccounts = 6;

const roleLabels: Record<string, string> = {
  Administrator: "Administrator",
  Operator: "Operater",
  Viewer: "Posmatrač",
};

function RoleCell({ role }: { role: UserListItem["role"] }) {
  // No role or several roles: the account needs a role change.
  if (role === null) {
    return <span className="user-flag user-flag--warning">Neispravna uloga</span>;
  }
  return <>{roleLabels[role] ?? role}</>;
}

function UserRow({ user }: { user: UserListItem }) {
  return (
    <tr>
      <td>{user.username}</td>
      <td>{user.firstName} {user.lastName}</td>
      <td><RoleCell role={user.role} /></td>
      <td>{user.isActive ? "Aktivan" : "Neaktivan"}</td>
      <td>{user.email}</td>
      <td>{user.phoneNumber}</td>
      <td>
        {user.isLockedOut && <span className="user-flag">Zaključan</span>}
        {user.mustChangePassword && <span className="user-flag">Čeka promenu lozinke</span>}
      </td>
    </tr>
  );
}

function ListFailure({ error }: { error: unknown }) {
  // A 401 is a confirmed session loss handled centrally, and a connectivity failure has its
  // own notice with a retry; neither is a list problem.
  if (isUnauthorized(error) || isConnectivityFailure(error)) {
    return null;
  }
  if (isForbidden(error)) {
    return <p className="alert" role="alert">Nemate pravo pristupa ovoj stranici.</p>;
  }
  return <p className="alert" role="alert">Lista korisnika trenutno nije dostupna.</p>;
}

export function UsersPage() {
  const [page, setPage] = useState(1);
  const users = useQuery({
    queryKey: ["users", "list", page],
    queryFn: () => getUsers(page),
    retry: false,
  });
  const list = users.data;
  const activeAccountCount = list ? Number(list.activeAccountCount) : 0;
  const totalPages = list ? Number(list.totalPages) : 0;

  return (
    <main className="private-page users-page">
      <section>
        <p className="eyebrow">TransportManager</p>
        <h1>Korisnici</h1>
        {users.isPending && <p>Učitavanje korisnika...</p>}
        {users.isError && <ListFailure error={users.error} />}
        {list && (
          <>
            <p>Aktivnih naloga: {activeAccountCount}</p>
            {activeAccountCount > maxActiveAccounts && (
              <p className="alert" role="alert">
                Aktivno je {activeAccountCount} naloga, a dozvoljeno je najviše {maxActiveAccounts}. Broj
                aktivnih naloga može se smanjiti samo deaktivacijom.
              </p>
            )}
            <div className="table-scroll">
              <table className="users-table">
                <thead>
                  <tr>
                    <th scope="col">Korisničko ime</th>
                    <th scope="col">Ime i prezime</th>
                    <th scope="col">Uloga</th>
                    <th scope="col">Status</th>
                    <th scope="col">E-pošta</th>
                    <th scope="col">Telefon</th>
                    <th scope="col">Oznake</th>
                  </tr>
                </thead>
                <tbody>
                  {list.items.map((user) => <UserRow key={user.id} user={user} />)}
                </tbody>
              </table>
            </div>
            {totalPages > 1 && (
              <nav className="pagination" aria-label="Stranice">
                <button
                  type="button"
                  className="secondary"
                  disabled={page <= 1}
                  onClick={() => setPage((current) => current - 1)}
                >
                  Prethodna
                </button>
                <span>Strana {page} od {totalPages}</span>
                <button
                  type="button"
                  className="secondary"
                  disabled={page >= totalPages}
                  onClick={() => setPage((current) => current + 1)}
                >
                  Sledeća
                </button>
              </nav>
            )}
          </>
        )}
      </section>
    </main>
  );
}
