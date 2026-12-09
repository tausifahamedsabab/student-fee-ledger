import { useEffect } from 'react';
import { BrowserRouter, Link, Navigate, Route, Routes, useLocation } from 'react-router-dom';
import { AppLayout } from './components/AppLayout';
import { PageContainer } from './components/PageContainer';
import { BranchProvider } from './context/BranchContext';
import { Admission } from './pages/Admission';
import { DailyCollection } from './pages/DailyCollection';
import { Setup } from './pages/Setup';
import { StudentDetails } from './pages/StudentDetails';
import { Students } from './pages/Students';

function ScrollToTop() {
  const { pathname } = useLocation();
  useEffect(() => {
    window.scrollTo({ top: 0 });
  }, [pathname]);
  return null;
}

function NotFound() {
  return (
    <PageContainer title="Page not found" description="The page you requested does not exist.">
      <Link
        to="/daily-collection"
        className="inline-flex items-center rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500"
      >
        Go to Daily Collection
      </Link>
    </PageContainer>
  );
}

export default function App() {
  return (
    <BranchProvider>
      <BrowserRouter>
        <ScrollToTop />
        <Routes>
          <Route element={<AppLayout />}>
            <Route index element={<Navigate to="/daily-collection" replace />} />
            <Route path="/setup" element={<Setup />} />
            <Route path="/admission" element={<Admission />} />
            <Route path="/students" element={<Students />} />
            <Route path="/students/:id" element={<StudentDetails />} />
            <Route path="/daily-collection" element={<DailyCollection />} />
            <Route path="*" element={<NotFound />} />
          </Route>
        </Routes>
      </BrowserRouter>
    </BranchProvider>
  );
}
