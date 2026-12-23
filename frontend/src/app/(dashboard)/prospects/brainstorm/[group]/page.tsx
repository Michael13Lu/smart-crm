import { Header } from '@/components/layout/Header';
import { BrainstormBoard } from '@/features/prospects/brainstorm/BrainstormBoard';

export default async function BrainstormPage({
  params,
}: {
  params: Promise<{ group: string }>;
}) {
  const { group } = await params;
  return (
    <>
      <Header title="Brainstorm" />
      <BrainstormBoard group={group} />
    </>
  );
}
