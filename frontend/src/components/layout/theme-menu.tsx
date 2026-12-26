import { MonitorIcon, MoonIcon, SunIcon } from 'lucide-react';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { setThemePreference, themePreferences, useThemePreference } from '@/lib/theme';

const options = {
  light: { label: 'Light', icon: SunIcon },
  dark: { label: 'Dark', icon: MoonIcon },
  system: { label: 'Match system', icon: MonitorIcon },
};

export function ThemeMenu() {
  const preference = useThemePreference();
  const { icon: CurrentIcon } = options[preference];

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" size="icon-sm" aria-label={`Theme: ${options[preference].label}`}>
          <CurrentIcon aria-hidden />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        <DropdownMenuRadioGroup value={preference}>
          {themePreferences.map((value) => {
            const { label, icon: Icon } = options[value];
            return (
              <DropdownMenuRadioItem
                key={value}
                value={value}
                onSelect={() => {
                  setThemePreference(value);
                }}
              >
                <Icon aria-hidden />
                {label}
              </DropdownMenuRadioItem>
            );
          })}
        </DropdownMenuRadioGroup>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
