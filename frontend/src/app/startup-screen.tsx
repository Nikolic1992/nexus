import { LogoMark } from '@/components/layout/logo';

/** Shown while the session is restored. Fades in late, so a fast start shows nothing instead of a flash. */
export function StartupScreen() {
  return (
    <div role="status" className="grid min-h-dvh place-items-center">
      <LogoMark className="size-10 animate-in duration-300 fill-mode-both [animation-delay:400ms] fade-in" />
      <span className="sr-only">Loading NEXUS</span>
    </div>
  );
}
