/** Two endpoints joined into an N: requests and the people who resolve them. */
export function LogoMark({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 24 24" aria-hidden className={className}>
      <rect width="24" height="24" rx="6" className="fill-[#0b5563]" />
      <path
        d="M7.5 16.5v-9l9 9v-9"
        fill="none"
        stroke="#fff"
        strokeWidth="2"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <circle cx="7.5" cy="7.5" r="2" className="fill-[#7fe0dc]" />
      <circle cx="16.5" cy="16.5" r="2" className="fill-[#7fe0dc]" />
    </svg>
  );
}
