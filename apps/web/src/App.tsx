import { useQuery } from "@tanstack/react-query";
import { Loader2, ServerCrash } from "lucide-react";
import { Suspense, lazy } from "react";
import { Navigate, Outlet, Route, Routes } from "react-router";

import { meOptions } from "@/api/queries";
import { Layout } from "@/components/Layout";
import { Button } from "@/components/ui/button";
import { LoginPage } from "@/pages/LoginPage";

// Route-level code splitting: each page is its own chunk.
const DashboardPage = lazy(() => import("@/pages/DashboardPage").then((m) => ({ default: m.DashboardPage })));
const TimelinePage = lazy(() => import("@/pages/TimelinePage").then((m) => ({ default: m.TimelinePage })));
const DocumentsPage = lazy(() => import("@/pages/DocumentsPage").then((m) => ({ default: m.DocumentsPage })));
const ReviewPage = lazy(() => import("@/pages/ReviewPage").then((m) => ({ default: m.ReviewPage })));
const AskPage = lazy(() => import("@/pages/AskPage").then((m) => ({ default: m.AskPage })));
const RecordDetailPage = lazy(() => import("@/pages/RecordDetailPage").then((m) => ({ default: m.RecordDetailPage })));
const RecordFormPage = lazy(() => import("@/pages/RecordFormPage").then((m) => ({ default: m.RecordFormPage })));
const TrashPage = lazy(() => import("@/pages/TrashPage").then((m) => ({ default: m.TrashPage })));
const NotFoundPage = lazy(() => import("@/pages/NotFoundPage").then((m) => ({ default: m.NotFoundPage })));
const HealthLayout = lazy(() => import("@/pages/health/HealthLayout").then((m) => ({ default: m.HealthLayout })));
const LabResultsPage = lazy(() => import("@/pages/health/LabResultsPage").then((m) => ({ default: m.LabResultsPage })));
const MedicationsPage = lazy(() => import("@/pages/health/MedicationsPage").then((m) => ({ default: m.MedicationsPage })));
const ConditionsPage = lazy(() => import("@/pages/health/ConditionsPage").then((m) => ({ default: m.ConditionsPage })));
const AllergiesPage = lazy(() => import("@/pages/health/AllergiesPage").then((m) => ({ default: m.AllergiesPage })));

function FullScreenMessage({ children }: { children: React.ReactNode }) {
  return (
    <div className="flex min-h-dvh items-center justify-center bg-background">
      <div className="flex flex-col items-center gap-3 text-muted-foreground">{children}</div>
    </div>
  );
}

function PageLoading() {
  return (
    <FullScreenMessage>
      <Loader2 className="size-6 animate-spin" />
      <p className="text-sm">Loading…</p>
    </FullScreenMessage>
  );
}

function RequireAuth() {
  const query = useQuery(meOptions());

  if (query.isPending) {
    return (
      <FullScreenMessage>
        <Loader2 className="size-6 animate-spin" />
        <p className="text-sm">Loading…</p>
      </FullScreenMessage>
    );
  }

  if (query.isError) {
    return (
      <FullScreenMessage>
        <ServerCrash className="size-6" />
        <p className="text-sm">Cannot reach the server.</p>
        <Button variant="outline" size="sm" onClick={() => void query.refetch()}>
          Retry
        </Button>
      </FullScreenMessage>
    );
  }

  if (!query.data.authenticated) {
    return <Navigate to="/login" replace />;
  }

  return <Outlet />;
}

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route element={<RequireAuth />}>
        <Route element={<Layout />}>
          <Route
            path="/"
            element={
              <Suspense fallback={<PageLoading />}>
                <DashboardPage />
              </Suspense>
            }
          />
          <Route
            path="/timeline"
            element={
              <Suspense fallback={<PageLoading />}>
                <TimelinePage />
              </Suspense>
            }
          />
          <Route
            path="/documents"
            element={
              <Suspense fallback={<PageLoading />}>
                <DocumentsPage />
              </Suspense>
            }
          />
          <Route
            path="/review"
            element={
              <Suspense fallback={<PageLoading />}>
                <ReviewPage />
              </Suspense>
            }
          />
          <Route
            path="/ask"
            element={
              <Suspense fallback={<PageLoading />}>
                <AskPage />
              </Suspense>
            }
          />
          <Route
            path="/health"
            element={
              <Suspense fallback={<PageLoading />}>
                <HealthLayout />
              </Suspense>
            }
          >
            <Route index element={<Navigate to="/health/labs" replace />} />
            <Route
              path="labs"
              element={
                <Suspense fallback={<PageLoading />}>
                  <LabResultsPage />
                </Suspense>
              }
            />
            <Route
              path="medications"
              element={
                <Suspense fallback={<PageLoading />}>
                  <MedicationsPage />
                </Suspense>
              }
            />
            <Route
              path="conditions"
              element={
                <Suspense fallback={<PageLoading />}>
                  <ConditionsPage />
                </Suspense>
              }
            />
            <Route
              path="allergies"
              element={
                <Suspense fallback={<PageLoading />}>
                  <AllergiesPage />
                </Suspense>
              }
            />
          </Route>
          <Route
            path="/records/new"
            element={
              <Suspense fallback={<PageLoading />}>
                <RecordFormPage mode="create" />
              </Suspense>
            }
          />
          <Route
            path="/records/:id"
            element={
              <Suspense fallback={<PageLoading />}>
                <RecordDetailPage />
              </Suspense>
            }
          />
          <Route
            path="/records/:id/edit"
            element={
              <Suspense fallback={<PageLoading />}>
                <RecordFormPage mode="edit" />
              </Suspense>
            }
          />
          <Route
            path="/trash"
            element={
              <Suspense fallback={<PageLoading />}>
                <TrashPage />
              </Suspense>
            }
          />
          <Route
            path="*"
            element={
              <Suspense fallback={<PageLoading />}>
                <NotFoundPage />
              </Suspense>
            }
          />
        </Route>
      </Route>
    </Routes>
  );
}
