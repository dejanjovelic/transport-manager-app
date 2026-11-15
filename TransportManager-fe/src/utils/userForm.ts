/** The server's required-field messages shared by the user-management forms (docs/DESIGN.md). */
export const firstNameMessage = "Ime je obavezno i može imati najviše 100 karaktera.";
export const lastNameMessage = "Prezime je obavezno i može imati najviše 100 karaktera.";
export const roleMessage = "Izabrana uloga nije ispravna.";

/** A React Hook Form rule: the trimmed value must not be empty. */
export const notBlank = (message: string) => (value: string) => value.trim() !== "" || message;
