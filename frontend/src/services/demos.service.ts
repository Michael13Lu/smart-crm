import api from "@/lib/axios";
import type { DemoContent } from "@/features/demos/types";

/** An example page of an invented business, shown to real businesses of a group by its public link. */
export interface Demo {
  id: string;
  /** Null = fits any business. */
  groupId?: string | null;
  groupName?: string | null;
  title: string;
  slug: string;
  isPublished: boolean;
  content: DemoContent;
  updatedAt: string;
}

export type SaveDemo = Pick<Demo, "groupId" | "title" | "slug" | "isPublished" | "content">;

export const demosService = {
  /** With a group: its demos and those that fit any business. */
  async list(groupId?: string): Promise<Demo[]> {
    const { data } = await api.get<Demo[]>("/api/demos", { params: groupId ? { groupId } : {} });
    return data;
  },
  async create(body: SaveDemo): Promise<Demo> {
    const { data } = await api.post<Demo>("/api/demos", body);
    return data;
  },
  async update(id: string, body: SaveDemo): Promise<Demo> {
    const { data } = await api.put<Demo>(`/api/demos/${id}`, body);
    return data;
  },
  async remove(id: string): Promise<void> {
    await api.delete(`/api/demos/${id}`);
  },
};
