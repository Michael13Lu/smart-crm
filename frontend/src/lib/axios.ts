import { trServer } from "@/lib/serverText";
import axios from "axios";

export const API_URL = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5103";

const api = axios.create({
  baseURL: API_URL,
  headers: { "Content-Type": "application/json" },
});

// Attach JWT token from localStorage on every request
api.interceptors.request.use((config) => {
  if (typeof window !== "undefined") {
    const token = localStorage.getItem("token");
    if (token) config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

// Redirect to /login on 401
api.interceptors.response.use(
  (res) => res,
  (error) => {
    if (error.response?.status === 401 && typeof window !== "undefined") {
      localStorage.removeItem("token");
      localStorage.removeItem("user");
      // A public demo stays open: the user may be showing it to a client when the session ends
      if (!window.location.pathname.startsWith("/demo/")) window.location.href = "/login";
    }
    const data = error.response?.data;
    if (typeof data === "string") error.response.data = trServer(data);
    else if (typeof data?.message === "string") data.message = trServer(data.message);
    return Promise.reject(error);
  }
);

export default api;
