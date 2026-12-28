import { Suspense } from 'react';
import { Header } from '@/components/layout/Header';
import { DiscussionsView } from '@/features/discussions/DiscussionsView';

export default function DiscussionsPage() {
  return (
    <>
      <Header title="Discussions" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <Suspense><DiscussionsView /></Suspense>
      </div>
    </>
  );
}
