import { Header } from '@/components/layout/Header';
import { ProjectsList } from '@/features/projects/ProjectsList';

export default function ProjectsPage() {
  return (
    <>
      <Header title="Orders" />
      <div className="flex-1 overflow-y-auto p-3 sm:p-6">
        <ProjectsList />
      </div>
    </>
  );
}
