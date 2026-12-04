import { Header } from '@/components/layout/Header';
import { LeadsTable } from '@/features/leads/LeadsTable';

export default function LeadsPage() {
  return (
    <>
      <Header title="Clients" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <LeadsTable />
      </div>
    </>
  );
}
