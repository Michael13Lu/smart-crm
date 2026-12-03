import { Header } from '@/components/layout/Header';
import { IncomeReportView } from '@/features/reports/IncomeReportView';

export default function ReportsPage() {
  return (
    <>
      <Header title="Income" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <IncomeReportView />
      </div>
    </>
  );
}
