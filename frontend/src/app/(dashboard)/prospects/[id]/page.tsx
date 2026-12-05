import { Header } from '@/components/layout/Header';
import { ProspectDetail } from '@/features/prospects/ProspectDetail';

export default async function ProspectDetailPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <>
      <Header title="Business" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <ProspectDetail id={id} />
      </div>
    </>
  );
}
