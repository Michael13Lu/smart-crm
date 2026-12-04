import { Header } from '@/components/layout/Header';
import { FindWorkView } from '@/features/find-work/FindWorkView';

export default function FindWorkPage() {
  return (
    <>
      <Header title="Find work" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <FindWorkView />
      </div>
    </>
  );
}
