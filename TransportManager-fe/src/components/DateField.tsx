import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { DayPicker } from "react-day-picker";
import { srLatn } from "react-day-picker/locale/sr-Latn";
import { CalendarDays } from "lucide-react";
import { useController, type Control, type FieldPath, type FieldValues } from "react-hook-form";
import { placeCalendar } from "../utils/calendarPlacement";
import { dateFieldHint, formatDateText, invalidDateMessage, parseDateText } from "../utils/dateText";
import { takesFocusOnPress } from "../utils/focusables";

/**
 * An optional date field in the Serbian format `dd.MM.yyyy.`, whatever the browser's language
 * (docs/DESIGN.md, "Date field"), with a calendar opened from the button next to it. The form
 * holds the text as typed; `dateTextToIso` turns it into the API's `yyyy-MM-dd`. Text that is not
 * a date gets the field error on save and keeps its text; leaving the field with a valid date
 * rewrites it in the normal form (`5,3,2027` as `05.03.2027.`).
 *
 * The calendar follows the WAI-ARIA date picker dialog example: it opens on the field's date (or
 * the current month) with focus on that day (or today); choosing a day fills the field, and
 * choosing or Escape closes it with focus back on the button (Escape in the text box closes it and
 * leaves focus there). A press outside closes it too,
 * focus going to the pressed control or, on a spot that takes no focus, back to the button; Tab
 * out of it closes it as well. It is placed against the window, so no scrolling ancestor clips
 * it, and follows the field when the page scrolls or the window is resized.
 */
export function DateField<T extends FieldValues>({
  id,
  label,
  name,
  control,
}: {
  id: string;
  label: string;
  name: FieldPath<T>;
  control: Control<T>;
}) {
  const {
    field: { ref: fieldRef, name: fieldName, value: fieldValue, onChange, onBlur },
    fieldState,
  } = useController({
    name,
    control,
    rules: { validate: (value: string) => parseDateText(value) !== undefined || invalidDateMessage },
  });
  const value = fieldValue as string;
  // The date the calendar opened on; `undefined` when the field was empty or not a date.
  const [opened, setOpened] = useState<{ chosen: Date | undefined } | null>(null);
  const wrapperRef = useRef<HTMLDivElement>(null);
  const rowRef = useRef<HTMLDivElement>(null);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const calendarRef = useRef<HTMLDivElement>(null);
  // Removes the click listener that returns focus to the button after a press outside.
  const releaseFocusHold = useRef<(() => void) | null>(null);
  const open = opened !== null;
  const hintId = `${id}-hint`;
  const calendarId = `${id}-calendar`;

  const closeToButton = () => {
    setOpened(null);
    buttonRef.current?.focus({ preventScroll: true });
  };

  // Placed against the window before paint, and again when the page scrolls or the window is
  // resized (on a phone, the keyboard closing resizes it right after the calendar opens).
  useLayoutEffect(() => {
    if (!open) {
      return undefined;
    }
    const place = () => {
      const row = rowRef.current;
      const calendar = calendarRef.current;
      if (!row || !calendar) {
        return;
      }
      const placement = placeCalendar(
        row.getBoundingClientRect(),
        { width: calendar.offsetWidth, height: calendar.offsetHeight },
        {
          width: document.documentElement.clientWidth || window.innerWidth,
          height: document.documentElement.clientHeight || window.innerHeight,
        },
      );
      calendar.style.left = `${placement.left}px`;
      calendar.style.top = `${placement.top}px`;
      calendar.dataset.side = placement.side;
    };
    place();
    document.addEventListener("scroll", place, true);
    window.addEventListener("resize", place);
    return () => {
      document.removeEventListener("scroll", place, true);
      window.removeEventListener("resize", place);
    };
  }, [open]);

  // A press outside closes the calendar without a change.
  useEffect(() => {
    if (!open) {
      return undefined;
    }
    const closeOnOutsidePress = (event: Event) => {
      if (event.target instanceof Node && wrapperRef.current?.contains(event.target)) {
        return;
      }
      setOpened(null);
      if (takesFocusOnPress(event.target)) {
        // The pressed control takes focus, as the press itself would.
        return;
      }
      // The press would leave focus on the panel or the page, which the browser does after this
      // event; the click that ends the press puts it back on the button.
      const button = buttonRef.current;
      button?.focus({ preventScroll: true });
      const refocus = () => {
        releaseFocusHold.current = null;
        button?.focus({ preventScroll: true });
      };
      document.addEventListener("click", refocus, { capture: true, once: true });
      releaseFocusHold.current = () => document.removeEventListener("click", refocus, { capture: true });
    };
    document.addEventListener("pointerdown", closeOnOutsidePress, true);
    return () => document.removeEventListener("pointerdown", closeOnOutsidePress, true);
  }, [open]);

  // A press that never ended in a click (for example a touch that became a scroll) must not move
  // focus on a later, unrelated click.
  useEffect(() => {
    const release = () => {
      releaseFocusHold.current?.();
      releaseFocusHold.current = null;
    };
    document.addEventListener("pointerdown", release, true);
    return () => {
      document.removeEventListener("pointerdown", release, true);
      release();
    };
  }, []);

  // While the calendar is open, Escape anywhere in the field (calendar, button, or text box) closes
  // only the calendar: it is stopped here so that the side panel around the field stays open.
  // From inside the calendar focus goes back to the button; elsewhere it stays where it is.
  const onFieldKeyDown = (event: KeyboardEvent) => {
    if (event.key !== "Escape" || !open) {
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    if (event.target instanceof Node && calendarRef.current?.contains(event.target)) {
      closeToButton();
    } else {
      setOpened(null);
    }
  };

  return (
    <div
      className="date-field"
      ref={wrapperRef}
      onKeyDown={onFieldKeyDown}
      onBlur={(event) => {
        // Tab (or a press) moved focus to a control outside. Focus lost to nothing, such as the
        // window losing focus or a day button replaced on a month change, keeps it open.
        if (open && event.relatedTarget instanceof Node && !wrapperRef.current?.contains(event.relatedTarget)) {
          setOpened(null);
        }
      }}
    >
      <label htmlFor={id}>{label}</label>
      <div className="date-field__row" ref={rowRef}>
        <input
          id={id}
          ref={fieldRef}
          name={fieldName}
          value={value}
          inputMode="decimal"
          autoComplete="off"
          placeholder={dateFieldHint}
          aria-describedby={hintId}
          aria-invalid={Boolean(fieldState.error)}
          onChange={onChange}
          onBlur={() => {
            const date = parseDateText(value);
            if (date) {
              const normal = formatDateText(date);
              if (normal !== value) {
                onChange(normal);
              }
            }
            onBlur();
          }}
        />
        <button
          type="button"
          ref={buttonRef}
          className="secondary icon-button date-field__button"
          aria-label={`Izaberi datum: ${label}`}
          title="Izaberi datum"
          aria-haspopup="dialog"
          aria-expanded={open}
          aria-controls={open ? calendarId : undefined}
          onClick={() => setOpened(open ? null : { chosen: parseDateText(value) ?? undefined })}
        >
          <CalendarDays aria-hidden="true" />
        </button>
        {opened && (
          <div
            ref={calendarRef}
            id={calendarId}
            className="date-field__calendar"
            role="dialog"
            aria-label={`Izaberi datum: ${label}`}
          >
            <DayPicker
              mode="single"
              required
              locale={srLatn}
              selected={opened.chosen}
              defaultMonth={opened.chosen}
              autoFocus
              onSelect={(date) => {
                onChange(formatDateText(date));
                closeToButton();
              }}
            />
          </div>
        )}
      </div>
      <span id={hintId} hidden>{dateFieldHint}</span>
      {fieldState.error && <p className="field-error">{fieldState.error.message}</p>}
    </div>
  );
}
