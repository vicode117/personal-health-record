import { useQuery } from "@tanstack/react-query";
import { Loader2, ServerCrash } from "lucide-react";
import { Navigate, Outlet, Route, Routes } from "react-router";

import { meOptions } from "@/api/queries";
import { Layout } from "@/components/Layout";
import { Button } from "@/components/ui/button";
import { DocumentsPage } from "@/pages/DocumentsPage";
import { DashboardPage } from "@/pages/DashboardPage";
import { ReviewPage } from "@/pages/ReviewPage";
import { AskPage } from "@/pages/AskPage";
import { HealthLayout } from "@/pages/health/HealthLayout";
import { LabResultsPage } from "@/pages/health/LabResultsPage";
import { MedicationsPage } from "@/pages/health/MedicationsPage";
import { ConditionsPage } from "@/pages/health/ConditionsPage";
import { AllergiesPage } from "@/pages/health/AllergiesPage";
import { LoginPage } from "@/pages/LoginPage";
import { NotFoundPage } from "@/pages/NotFoundPage";
import { RecordDetailPage } from "@/pages/RecordDetailPage";
import { RecordFormPage } from "@/pages/RecordFormPage";
import { TimelinePage } from "@/pages/TimelinePage";
import { TrashPage } from "@/pages/TrashPage";

function FullScreenMessage({ children }: { children: React.ReactNode }) {
  return (
    <div className="flex min-h-dvh items-center justify-center bg-background">
      <div className="flex flex-col items-center gap-3 text-muted-foreground">{children}</div>
    </div>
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
          <Route path="/" element={<DashboardPage />} />
          <Route path="/timeline" element={<TimelinePage />} />
          <Route path="/documents" element={<DocumentsPage />} />
          <Route path="/review" element={<ReviewPage />} />
          <Route path="/ask" element={<AskPage />} />
          <Route path="/health" element={<HealthLayout />}>
            <Route index element={<Navigate to="/health/labs" replace />} />
            <Route path="labs" element={<LabResultsPage />} />
            <Route path="medications" element={<MedicationsPage />} />
            <Route path="conditions" element={<ConditionsPage />} />
            <Route path="allergies" element={<AllergiesPage />} />
          </Route>
          <Route path="/records/new" element={<RecordFormPage mode="create" />} />
          <Route path="/records/:id" element={<RecordDetailPage />} />
          <Route path="/records/:id/edit" element={<RecordFormPage mode="edit" />} />
          <Route path="/trash" element={<TrashPage />} />
          <Route path="*" element={<NotFoundPage />} />
        </Route>
      </Route>
    </Routes>
  );
}
