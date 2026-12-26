import { Outlet } from 'react-router';
import { LogoMark } from '@/components/layout/logo';
import { ThemeMenu } from '@/components/layout/theme-menu';

export function AuthLayout() {
  return (
    <div className="grid min-h-dvh lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]">
      <div className="flex flex-col px-6 py-5 sm:px-10">
        <header className="flex items-center justify-between">
          <span className="flex items-center gap-2.5">
            <LogoMark className="size-7" />
            <span className="font-semibold tracking-[0.08em]">NEXUS</span>
          </span>
          <ThemeMenu />
        </header>
        <main className="flex flex-1 items-center py-10">
          <div className="mx-auto w-full max-w-88">
            <Outlet />
          </div>
        </main>
      </div>
      <BrandPanel />
    </div>
  );
}

/** The mark at building scale: requests on one side, the people who resolve them on the other. */
function BrandPanel() {
  return (
    <div className="relative hidden overflow-hidden bg-[#0b3f4a] lg:block">
      <svg
        viewBox="0 0 600 800"
        preserveAspectRatio="xMidYMid slice"
        aria-hidden
        className="absolute inset-0 size-full"
      >
        <g fill="none" stroke="#7fe0dc" strokeLinecap="round" strokeLinejoin="round">
          <path d="M150 620V180l300 440V180" strokeWidth="2" strokeOpacity="0.9" />
          <path d="M60 620V180l300 440V180M240 620V180l300 440V180" strokeWidth="1.5" strokeOpacity="0.22" />
          <path d="M-30 620V180l300 440V180M330 620V180l300 440V180" strokeWidth="1.5" strokeOpacity="0.1" />
        </g>
        <circle cx="150" cy="180" r="11" fill="#7fe0dc" />
        <circle cx="450" cy="620" r="11" fill="#7fe0dc" />
      </svg>
      <p className="absolute bottom-10 left-10 text-lg leading-7 font-medium text-[#d9f3f1]">
        One workspace.
        <br />
        Every request.
        <br />
        Complete visibility.
      </p>
    </div>
  );
}
