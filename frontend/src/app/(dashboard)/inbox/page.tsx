import { Header } from '@/components/layout/Header';
import { NotesView } from '@/features/notes/NotesView';

export default function InboxPage() {
  return (
    <>
      <Header title="Inbox" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <NotesView />
      </div>
    </>
  );
}
