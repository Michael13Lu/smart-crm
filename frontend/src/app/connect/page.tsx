import { Suspense } from "react";
import { ConnectAssistant } from "@/features/settings/ConnectAssistant";

/** Where an assistant (ChatGPT) sends the user to allow access to Smart CRM. */
export default function ConnectPage() {
  return (
    <Suspense fallback={null}>
      <ConnectAssistant />
    </Suspense>
  );
}
