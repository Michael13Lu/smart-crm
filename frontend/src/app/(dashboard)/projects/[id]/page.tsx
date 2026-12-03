import { Header } from '@/components/layout/Header';
import { ProjectDetail } from '@/features/projects/ProjectDetail';

export default async function ProjectDetailPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <>
      <Header title="Order" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <ProjectDetail id={id} />
      </div>
    </>
  );
}
