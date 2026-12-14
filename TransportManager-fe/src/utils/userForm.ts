/** The server's required-field messages shared by the user-management forms (docs/DESIGN.md). */
export const firstNameMessage = "Ime je obavezno i može imati najviše 100 karaktera.";
export const lastNameMessage = "Prezime je obavezno i može imati najviše 100 karaktera.";
export const roleMessage = "Izabrana uloga nije ispravna.";

/** A React Hook Form rule: the trimmed value must not be empty. */
export const notBlank = (message: string) => (value: string) => value.trim() !== "" || message;

/** The server's whitespace normalization: trimmed, with every inner run of whitespace one space. */
export const normalizeWhitespace = (value: string) => value.trim().split(/\s+/).join(" ");

/** A React Hook Form rule: at most `maximum` characters once `normalize` has run. */
export const atMost = (maximum: number, normalize: (value: string) => string, message: string) => (value: string) =>
  normalize(value).length <= maximum || message;
