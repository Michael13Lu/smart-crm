import { Header } from '@/components/layout/Header';
import { ProspectsView } from '@/features/prospects/ProspectsView';

export default function ProspectsPage() {
  return (
    <>
      <Header title="Prospects" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <ProspectsView />
      </div>
    </>
  );
}
