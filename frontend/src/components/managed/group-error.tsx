/** The message for a group of fields as a whole, such as "Enter at least one target." */
export function GroupError({ errors }: { errors: readonly unknown[] }) {
  const [first] = errors;
  const message =
    typeof first === 'string'
      ? first
      : typeof first === 'object' && first !== null && 'message' in first
        ? String(first.message)
        : undefined;

  return (
    message && (
      <p role="alert" className="text-sm text-tone-danger">
        {message}
      </p>
    )
  );
}
