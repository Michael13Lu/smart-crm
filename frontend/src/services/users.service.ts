import api from "@/lib/axios";
import type { ManagedUser, UserRole } from "@/types";

/** Administrator-only user management (api/users). */
export const usersService = {
  async getAll(): Promise<ManagedUser[]> {
    const { data } = await api.get<ManagedUser[]>("/api/users");
    return data;
  },

  async create(body: { email: string; fullName: string; role: UserRole; password: string }): Promise<ManagedUser> {
    const { data } = await api.post<ManagedUser>("/api/users", body);
    return data;
  },

  async update(id: string, body: { fullName?: string; role?: UserRole; isActive?: boolean }): Promise<ManagedUser> {
    const { data } = await api.put<ManagedUser>(`/api/users/${id}`, body);
    return data;
  },

  async resetPassword(id: string, password: string): Promise<ManagedUser> {
    const { data } = await api.post<ManagedUser>(`/api/users/${id}/password`, { password });
    return data;
  },
};
