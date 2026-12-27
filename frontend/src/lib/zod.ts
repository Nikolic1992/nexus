import { z } from 'zod';

// Zod would otherwise compile its checks with `new Function`, which the content security policy forbids. This
// has to run before the first schema is made, so every schema takes `z` from here and not from the package.
z.config({ jitless: true });

export { z };
