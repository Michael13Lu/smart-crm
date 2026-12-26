import { Suspense } from "react";
import { Header } from "@/components/layout/Header";
import { FindJobView } from "@/features/find-job/FindJobView";

export default function FindJobPage() {
  return (
    <>
      <Header title="Find job" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <Suspense><FindJobView /></Suspense>
      </div>
    </>
  );
}
