import { Header } from '@/components/layout/Header';
import { BrainstormList } from '@/features/prospects/brainstorm/BrainstormList';

export default function BrainstormListPage() {
  return (
    <>
      <Header title="Brainstorm characteristics" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <BrainstormList />
      </div>
    </>
  );
}
