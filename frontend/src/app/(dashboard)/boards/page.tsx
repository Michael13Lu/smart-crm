import { Header } from '@/components/layout/Header';
import { BoardsList } from '@/features/boards/BoardsList';

export default function BoardsPage() {
  return (
    <>
      <Header title="Diagrams" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <BoardsList />
      </div>
    </>
  );
}
