import { Header } from '@/components/layout/Header';
import { BoardEditor } from '@/features/boards/BoardEditor';

export default async function BoardPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <>
      <Header title="Diagram" />
      <BoardEditor id={id} />
    </>
  );
}
