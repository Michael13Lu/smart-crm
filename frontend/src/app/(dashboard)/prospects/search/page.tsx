import { Header } from '@/components/layout/Header';
import { PlaceSearchView } from '@/features/prospects/PlaceSearchView';

export default function ProspectSearchPage() {
  return (
    <>
      <Header title="Find businesses on Google" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <PlaceSearchView />
      </div>
    </>
  );
}
