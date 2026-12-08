/** Account rules shared by the sign-up form (live hints) and the server (which enforces them). */

export const PASSWORD_HINT = "Password should be at least 15 characters OR at least 8 characters including a number and a lowercase letter.";
export const USERNAME_HINT = "Username may only contain alphanumeric characters or single hyphens, and cannot begin or end with a hyphen.";

export const PASSWORD_MAX = 128;
export const USERNAME_MAX = 39;

/** At least 15 characters, or at least 8 with a number and a lowercase letter. */
export function passwordOk(password: string) {
  if (password.length > PASSWORD_MAX) return false;
  if (password.length >= 15) return true;
  return password.length >= 8 && /[0-9]/.test(password) && /[a-z]/.test(password);
}

/** The parts of the password rule a password meets, for the live hint. */
export function passwordChecks(password: string) {
  return {
    long: password.length >= 15,
    min: password.length >= 8,
    number: /[0-9]/.test(password),
    lowercase: /[a-z]/.test(password),
  };
}

/** Handles nobody may take: the brand, staff-sounding names and the site's own paths. */
const RESERVED = new Set([
  "admin", "administrator", "riffover", "flagon", "moderator", "mod", "staff", "support", "help", "root", "system",
  "official", "marketplace", "discover", "explore", "account", "settings", "sign-in", "sign-up", "auth", "api", "uploads", "terms", "privacy",
  // /me/following/shares is a route, so nobody can be followed by that name.
  "shares",
]);

const USERNAME_PATTERN = /^[a-z0-9](?:[a-z0-9]|-(?=[a-z0-9]))*$/i;

/** Null when the username is acceptable, otherwise why not. Case doesn't matter for uniqueness (stored lowercased). */
export function usernameProblem(name: string): string | null {
  if (!name) return "Username can't be blank.";
  if (name.length > USERNAME_MAX) return `Username is too long (maximum is ${USERNAME_MAX} characters).`;
  if (!USERNAME_PATTERN.test(name)) return USERNAME_HINT;
  if (RESERVED.has(name.toLowerCase())) return `Username ${name} is unavailable.`;
  return null;
}

export const usernameOk = (name: string) => usernameProblem(name) === null;

export const COUNTRY_HINT = "Used for regional settings and to send you occasional updates if you opt in.";

/** ISO 3166-1 alpha-2 codes. Names come from Intl.DisplayNames so they're spelled the way the browser does. */
export const COUNTRY_CODES = (
  "AD AE AF AG AI AL AM AO AQ AR AS AT AU AW AX AZ BA BB BD BE BF BG BH BI BJ BL BM BN BO BQ BR BS BT BV BW BY BZ CA CC CD CF CG CH CI CK CL CM CN CO CR CU CV CW CX CY CZ " +
  "DE DJ DK DM DO DZ EC EE EG EH ER ES ET FI FJ FK FM FO FR GA GB GD GE GF GG GH GI GL GM GN GP GQ GR GS GT GU GW GY HK HM HN HR HT HU ID IE IL IM IN IO IQ IR IS IT JE JM JO JP " +
  "KE KG KH KI KM KN KP KR KW KY KZ LA LB LC LI LK LR LS LT LU LV LY MA MC MD ME MF MG MH MK ML MM MN MO MP MQ MR MS MT MU MV MW MX MY MZ NA NC NE NF NG NI NL NO NP NR NU NZ " +
  "OM PA PE PF PG PH PK PL PM PN PR PS PT PW PY QA RE RO RS RU RW SA SB SC SD SE SG SH SI SJ SK SL SM SN SO SR SS ST SV SX SY SZ TC TD TF TG TH TJ TK TL TM TN TO TR TT TV TW TZ " +
  "UA UG UM US UY UZ VA VC VE VG VI VN VU WF WS YE YT ZA ZM ZW"
).split(" ");

const COUNTRY_SET = new Set(COUNTRY_CODES);
export const isCountryCode = (code: unknown): code is string => typeof code === "string" && COUNTRY_SET.has(code);

/** Countries sorted by name, for the select. */
export function countryOptions(locale = "en") {
  const names = new Intl.DisplayNames([locale], { type: "region" });
  return COUNTRY_CODES.map((code) => ({ code, name: names.of(code) ?? code })).sort((a, b) => a.name.localeCompare(b.name, locale));
}
