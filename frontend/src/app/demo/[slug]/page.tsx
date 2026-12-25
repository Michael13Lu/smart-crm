import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { DemoPage } from "@/features/demos/DemoPage";
import type { DemoContent } from "@/features/demos/types";

type Props = { params: Promise<{ slug: string }> };

const API = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5103";

/** Kept for a minute and then renewed behind the visitor's back, so a sleeping server does not keep a client waiting. */
async function load(slug: string): Promise<DemoContent | null> {
  if (!/^[a-z0-9-]{1,60}$/.test(slug)) return null;
  const res = await fetch(`${API}/api/demos/public/${slug}`, { next: { revalidate: 60, tags: [`demo:${slug}`] } });
  if (res.status === 404) return null;
  if (!res.ok) throw new Error(`The demo could not be read (${res.status}).`);
  return res.json();
}

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const demo = await load((await params).slug);
  // An invented business must not turn up in a search
  return { title: demo?.businessName ?? "Smart CRM", description: demo?.headline ?? "", robots: { index: false, follow: false } };
}

/** The public example page: opened by anyone with the link, no account needed. */
export default async function PublicDemoPage({ params }: Props) {
  const demo = await load((await params).slug);
  if (!demo) notFound();
  return <DemoPage content={demo} />;
}
