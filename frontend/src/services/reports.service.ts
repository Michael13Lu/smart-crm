import api from "@/lib/axios";
import type { IncomeReport } from "@/types";

export const reportsService = {
  async income(months = 12): Promise<IncomeReport> {
    const { data } = await api.get<IncomeReport>("/api/reports/income", { params: { months } });
    return data;
  },
};
