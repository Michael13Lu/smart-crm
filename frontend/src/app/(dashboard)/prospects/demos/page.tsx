import { Header } from '@/components/layout/Header';
import { DemosView } from '@/features/demos/DemosView';

export default function DemosPage() {
  return (
    <>
      <Header title="Demos" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <DemosView />
      </div>
    </>
  );
}
