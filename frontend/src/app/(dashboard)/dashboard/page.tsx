import { Header } from '@/components/layout/Header';
import { OrdersOverview } from '@/features/dashboard/OrdersOverview';
import { RecentActivity } from '@/features/dashboard/RecentActivity';

export default function DashboardPage() {
  return (
    <>
      <Header title="Dashboard" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6 space-y-6">
        <OrdersOverview />
        <RecentActivity />
      </div>
    </>
  );
}
