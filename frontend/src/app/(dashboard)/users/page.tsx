import { Header } from '@/components/layout/Header';
import { UsersPanel } from '@/features/users/UsersPanel';

export default function UsersPage() {
  return (
    <>
      <Header title="Users" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <UsersPanel />
      </div>
    </>
  );
}
