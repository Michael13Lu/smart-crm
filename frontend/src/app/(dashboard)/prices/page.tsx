import { Header } from '@/components/layout/Header';
import { PriceListView } from '@/features/prices/PriceListView';

export default function PricesPage() {
  return (
    <>
      <Header title="Price list" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <PriceListView />
      </div>
    </>
  );
}
