import type { FieldPath } from "react-hook-form";

/** The editable fields of a driver, the same in the create and the edit form. */
export type DriverForm = {
  firstName: string;
  lastName: string;
  phoneNumber: string;
  note: string;
};

export const driverFieldNames: FieldPath<DriverForm>[] = ["firstName", "lastName", "phoneNumber", "note"];

export const emptyDriverForm: DriverForm = { firstName: "", lastName: "", phoneNumber: "", note: "" };
