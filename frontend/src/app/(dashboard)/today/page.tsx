import { Header } from '@/components/layout/Header';
import { TodayView } from '@/features/projects/TodayView';

export default function TodayPage() {
  return (
    <>
      <Header title="Today" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <TodayView />
      </div>
    </>
  );
}
