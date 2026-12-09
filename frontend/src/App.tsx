import { useEffect } from 'react';
import { BrowserRouter, Link, Navigate, Route, Routes, useLocation } from 'react-router-dom';
import { AppLayout } from './components/AppLayout';
import { ErrorBoundary } from './components/ErrorBoundary';
import { PageContainer } from './components/PageContainer';
import { ToastProvider } from './components/Toast';
import { PRIMARY_BUTTON_CLASSES } from './components/formClasses';
import { BranchProvider } from './context/BranchContext';
import { Admission } from './pages/Admission';
import { BranchDues } from './pages/BranchDues';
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
      <Link to="/daily-collection" className={PRIMARY_BUTTON_CLASSES}>
        Go to Daily Collection
      </Link>
    </PageContainer>
  );
}

export default function App() {
  return (
    <ErrorBoundary>
      <ToastProvider>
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
                <Route path="/branch-dues" element={<BranchDues />} />
                <Route path="*" element={<NotFound />} />
              </Route>
            </Routes>
          </BrowserRouter>
        </BranchProvider>
      </ToastProvider>
    </ErrorBoundary>
  );
}
