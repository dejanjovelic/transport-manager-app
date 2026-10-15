export const passwordPolicyMessage =
  "Lozinka mora imati najmanje 8 karaktera, najmanje jedno veliko slovo, jedno malo slovo, jednu cifru i jedan specijalni karakter.";

export function satisfiesPasswordPolicy(value: string) {
  return value.length >= 8
    && /\p{Lu}/u.test(value)
    && /\p{Ll}/u.test(value)
    && /[0-9]/.test(value)
    && /[^\p{L}\p{N}]/u.test(value);
}
