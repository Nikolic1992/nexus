import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { createBrowserRouter, RouterProvider } from 'react-router';
import { Providers } from '@/app/providers';
import { createQueryClient } from '@/app/query-client';
import { createRoutes } from '@/app/routes';
import { connectSession } from '@/features/auth/session';
import '@/styles/index.css';

const container = document.getElementById('root');
if (!container) throw new Error('Missing #root element.');

const queryClient = createQueryClient();
connectSession(queryClient);
const router = createBrowserRouter(createRoutes(queryClient));

createRoot(container).render(
  <StrictMode>
    <Providers queryClient={queryClient}>
      <RouterProvider router={router} />
    </Providers>
  </StrictMode>,
);
