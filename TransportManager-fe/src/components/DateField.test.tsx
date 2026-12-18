import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useForm } from "react-hook-form";
import { afterEach, describe, expect, it, vi } from "vitest";
import { DateField } from "./DateField";

type Form = { expires: string; inspection: string };

const message = "Datum nije ispravan. Unesite ga na primer kao 20.12.2026.";

function Harness({ initial = "", onSave }: { initial?: string; onSave: (values: Form) => void }) {
  const { control, handleSubmit } = useForm<Form>({ defaultValues: { expires: initial, inspection: "" } });
  return (
    <form onSubmit={handleSubmit(onSave)} noValidate>
      <DateField id="expires" label="Registracija ističe" name="expires" control={control} />
      <DateField id="inspection" label="Tehnički pregled" name="inspection" control={control} />
      <p>Prazan prostor</p>
      <button type="submit">Sačuvaj</button>
    </form>
  );
}

function start(initial = "") {
  const onSave = vi.fn();
  render(<Harness initial={initial} onSave={onSave} />);
  return { onSave, input: screen.getByLabelText("Registracija ističe") as HTMLInputElement };
}

const calendarButton = () => screen.getByRole("button", { name: "Izaberi datum: Registracija ističe" });
const calendar = () => screen.queryByRole("dialog", { name: "Izaberi datum: Registracija ističe" });

async function openCalendar() {
  await userEvent.click(calendarButton());
  return calendar()!;
}

afterEach(() => {
  vi.useRealTimers();
});

describe("DateField typing", () => {
  it.each(["5.3.2027", "05.03.2027.", "5,3,2027", "5-3-2027", " 5.3.2027 "])(
    "accepts %j and rewrites it as 05.03.2027. on leaving the field",
    async (text) => {
      const { input, onSave } = start();
      await userEvent.type(input, text, { delay: null });
      expect(input).toHaveValue(text);

      await userEvent.tab();

      expect(input).toHaveValue("05.03.2027.");
      await userEvent.click(screen.getByRole("button", { name: "Sačuvaj" }));
      expect(onSave).toHaveBeenCalledWith(expect.objectContaining({ expires: "05.03.2027." }), expect.anything());
      expect(screen.queryByText(message)).not.toBeInTheDocument();
    },
  );

  it.each(["31.02.2027", "5/3/2027", "5.3.27", "abc", "01.01.0000"])(
    "shows the single message for %j on Sačuvaj, keeps the text, and does not save",
    async (text) => {
      const { input, onSave } = start();
      await userEvent.type(input, text, { delay: null });
      await userEvent.tab();
      // Not checked before Sačuvaj, and never rewritten.
      expect(screen.queryByText(message)).not.toBeInTheDocument();
      expect(input).toHaveValue(text);

      await userEvent.click(screen.getByRole("button", { name: "Sačuvaj" }));

      expect(await screen.findByText(message)).toBeInTheDocument();
      expect(screen.getAllByText(message)).toHaveLength(1);
      expect(input).toHaveValue(text);
      expect(input).toHaveAttribute("aria-invalid", "true");
      expect(onSave).not.toHaveBeenCalled();
    },
  );

  it("clears the error live once the text becomes a valid date", async () => {
    const { input, onSave } = start();
    await userEvent.type(input, "31.02.2027", { delay: null });
    await userEvent.click(screen.getByRole("button", { name: "Sačuvaj" }));
    expect(await screen.findByText(message)).toBeInTheDocument();

    await userEvent.clear(input);
    await userEvent.type(input, "28.02.202", { delay: null });
    expect(screen.getByText(message)).toBeInTheDocument();
    await userEvent.type(input, "7", { delay: null });

    expect(screen.queryByText(message)).not.toBeInTheDocument();
    expect(input).toHaveAttribute("aria-invalid", "false");
    expect(onSave).not.toHaveBeenCalled();
  });

  it("clears the error live once the field is emptied", async () => {
    const { input } = start();
    await userEvent.type(input, "abc", { delay: null });
    await userEvent.click(screen.getByRole("button", { name: "Sačuvaj" }));
    expect(await screen.findByText(message)).toBeInTheDocument();

    await userEvent.clear(input);

    expect(screen.queryByText(message)).not.toBeInTheDocument();
  });

  it("accepts an empty field, which shows the format as placeholder and description, with a decimal keypad", async () => {
    const { input, onSave } = start();

    expect(input).toHaveValue("");
    expect(input).toHaveAttribute("placeholder", "npr. 20.12.2026.");
    expect(input).toHaveAccessibleDescription("npr. 20.12.2026.");
    expect(input).toHaveAttribute("inputmode", "decimal");
    expect(input).not.toHaveAttribute("type", "date");
    await userEvent.click(screen.getByRole("button", { name: "Sačuvaj" }));
    expect(onSave).toHaveBeenCalledWith({ expires: "", inspection: "" }, expect.anything());
  });
});

describe("DateField calendar", () => {
  it("names each calendar button after its own field, with the hover text Izaberi datum", () => {
    start();

    expect(calendarButton()).toHaveAttribute("title", "Izaberi datum");
    expect(screen.getByRole("button", { name: "Izaberi datum: Tehnički pregled" })).toHaveAttribute(
      "title",
      "Izaberi datum",
    );
    expect(calendarButton()).toHaveAttribute("aria-expanded", "false");
  });

  it("shows Latin Serbian month and day names with Monday first", async () => {
    start("20.12.2026.");

    const opened = await openCalendar();

    expect(within(opened).getByText("decembar 2026")).toBeInTheDocument();
    // The header row is hidden from screen readers; each day button carries its full name.
    const headers = Array.from(opened.querySelectorAll("thead th"), (header) => header.textContent);
    expect(headers).toEqual([
      "pon",
      "uto",
      "sre",
      "čet",
      "pet",
      "sub",
      "ned",
    ]);
    expect(within(opened).getByRole("button", { name: "Idite na sledeći mesec" })).toBeInTheDocument();
  });

  it("opens on the field's month with its day chosen and focused, without changing the text", async () => {
    const { input } = start("5,3,2027");

    const opened = await openCalendar();

    expect(calendarButton()).toHaveAttribute("aria-expanded", "true");
    expect(within(opened).getByText("mart 2027")).toBeInTheDocument();
    const chosen = within(opened).getByRole("button", { name: /^petak, 5\. mart 2027\., izabrano$/ });
    expect(chosen).toHaveFocus();
    expect(within(opened).getAllByRole("button", { name: /izabrano/ })).toHaveLength(1);
    expect(input).toHaveValue("5,3,2027");
  });

  it.each([
    ["an empty field", ""],
    ["invalid text", "31.02.2027"],
  ])("opens on the current month, with today focused and no day chosen, for %s", async (_case, text) => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date(2026, 11, 17, 10, 0));
    const { input } = start(text);

    const opened = await openCalendar();

    expect(within(opened).getByText("decembar 2026")).toBeInTheDocument();
    expect(within(opened).getByRole("button", { name: /^Danas, četvrtak, 17\. decembar 2026\.$/ })).toHaveFocus();
    expect(within(opened).queryAllByRole("button", { name: /izabrano/ })).toHaveLength(0);
    expect(input).toHaveValue(text);
  });

  it("fills the field in the normal form when a day is chosen, closes, and returns focus to the button", async () => {
    const { input, onSave } = start("31.02.2027");
    await userEvent.click(screen.getByRole("button", { name: "Sačuvaj" }));
    expect(await screen.findByText(message)).toBeInTheDocument();
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date(2027, 2, 1, 10, 0));
    const opened = await openCalendar();

    await userEvent.click(within(opened).getByRole("button", { name: /^petak, 5\. mart 2027\.$/ }));

    expect(input).toHaveValue("05.03.2027.");
    expect(calendar()).not.toBeInTheDocument();
    expect(calendarButton()).toHaveFocus();
    expect(calendarButton()).toHaveAttribute("aria-expanded", "false");
    // The error clears live, as when typing.
    expect(screen.queryByText(message)).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Sačuvaj" }));
    expect(onSave).toHaveBeenCalledWith(expect.objectContaining({ expires: "05.03.2027." }), expect.anything());
  });

  it("chooses a day from the keyboard", async () => {
    const { input } = start("20.12.2026.");
    await openCalendar();

    await userEvent.keyboard("{ArrowRight}{Enter}");

    expect(input).toHaveValue("21.12.2026.");
    expect(calendarButton()).toHaveFocus();
  });

  it("closes on Escape without a change, with focus on the button, and keeps Escape from reaching the page", async () => {
    const { input } = start("20.12.2026.");
    const documentEscape = vi.fn();
    const listener = (event: KeyboardEvent) => event.key === "Escape" && documentEscape();
    document.addEventListener("keydown", listener);
    try {
      const opened = await openCalendar();
      await userEvent.click(within(opened).getByRole("button", { name: "Idite na sledeći mesec" }));

      await userEvent.keyboard("{Escape}");

      expect(calendar()).not.toBeInTheDocument();
      expect(input).toHaveValue("20.12.2026.");
      expect(calendarButton()).toHaveFocus();
      expect(documentEscape).not.toHaveBeenCalled();
    } finally {
      document.removeEventListener("keydown", listener);
    }
  });

  it.each([
    ["a click", () => userEvent.click(screen.getByLabelText("Registracija ističe"))],
    [
      "Shift+Tab",
      async () => {
        // Back from the chosen day over the month arrows and the calendar button.
        for (let step = 0; step < 5 && document.activeElement !== screen.getByLabelText("Registracija ističe"); step++) {
          await userEvent.tab({ shift: true });
        }
      },
    ],
  ])(
    "closes on Escape when focus moved to its text box by %s, keeps focus there, and keeps Escape from reaching the page",
    async (_, moveToTextBox) => {
      const { input } = start("20.12.2026.");
      const documentEscape = vi.fn();
      const listener = (event: KeyboardEvent) => event.key === "Escape" && documentEscape();
      document.addEventListener("keydown", listener);
      try {
        await openCalendar();
        await moveToTextBox();
        expect(input).toHaveFocus();
        expect(calendar()).toBeInTheDocument();

        await userEvent.keyboard("{Escape}");

        expect(calendar()).not.toBeInTheDocument();
        expect(input).toHaveValue("20.12.2026.");
        expect(input).toHaveFocus();
        expect(documentEscape).not.toHaveBeenCalled();
      } finally {
        document.removeEventListener("keydown", listener);
      }
    },
  );

  it("lets a second Escape in its text box reach the page once the first has closed the calendar", async () => {
    const { input } = start("20.12.2026.");
    const documentEscape = vi.fn();
    const listener = (event: KeyboardEvent) => event.key === "Escape" && documentEscape();
    document.addEventListener("keydown", listener);
    try {
      await openCalendar();
      await userEvent.click(input);
      await userEvent.keyboard("{Escape}");
      expect(calendar()).not.toBeInTheDocument();
      expect(documentEscape).not.toHaveBeenCalled();

      await userEvent.keyboard("{Escape}");

      expect(documentEscape).toHaveBeenCalledTimes(1);
      expect(input).toHaveValue("20.12.2026.");
    } finally {
      document.removeEventListener("keydown", listener);
    }
  });

  it("closes on a press on a spot outside that takes no focus, with focus back on the button", async () => {
    const { input } = start("20.12.2026.");
    const opened = await openCalendar();
    await userEvent.click(within(opened).getByRole("button", { name: "Idite na sledeći mesec" }));

    await userEvent.click(screen.getByText("Prazan prostor"));

    expect(calendar()).not.toBeInTheDocument();
    expect(input).toHaveValue("20.12.2026.");
    expect(calendarButton()).toHaveFocus();
    // The next press elsewhere is not affected.
    await userEvent.click(screen.getByLabelText("Tehnički pregled"));
    expect(screen.getByLabelText("Tehnički pregled")).toHaveFocus();
  });

  it("closes on a press on a container that only code can focus, such as the side panel, with focus back on the button", async () => {
    const onSave = vi.fn();
    render(
      <section tabIndex={-1} aria-label="Panel">
        <h2>Naslov panela</h2>
        <Harness initial="20.12.2026." onSave={onSave} />
      </section>,
    );
    await openCalendar();

    await userEvent.click(screen.getByText("Naslov panela"));

    expect(calendar()).not.toBeInTheDocument();
    expect(screen.getByLabelText("Registracija ističe")).toHaveValue("20.12.2026.");
    expect(calendarButton()).toHaveFocus();
  });

  it("closes on a press on another control, which keeps the focus", async () => {
    const { input } = start("20.12.2026.");
    await openCalendar();

    await userEvent.click(screen.getByLabelText("Tehnički pregled"));

    expect(calendar()).not.toBeInTheDocument();
    expect(input).toHaveValue("20.12.2026.");
    expect(screen.getByLabelText("Tehnički pregled")).toHaveFocus();
  });

  it("closes when Tab moves focus out of it", async () => {
    start("20.12.2026.");
    const opened = await openCalendar();
    // From the chosen day (the grid's only stop) Tab goes on to the next field.
    expect(within(opened).getByRole("button", { name: /izabrano/ })).toHaveFocus();

    await userEvent.tab();

    expect(calendar()).not.toBeInTheDocument();
    expect(screen.getByLabelText("Tehnički pregled")).toHaveFocus();
  });

  it("closes on a second press on its button", async () => {
    start();
    await openCalendar();

    await userEvent.click(calendarButton());

    expect(calendar()).not.toBeInTheDocument();
  });
});
