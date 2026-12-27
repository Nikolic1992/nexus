/** The form of every identifier in an address. Anything else would only be refused by the server. */
export function isIdentifier(value: string): boolean {
  return /^[\da-f]{8}(-[\da-f]{4}){3}-[\da-f]{12}$/i.test(value);
}
