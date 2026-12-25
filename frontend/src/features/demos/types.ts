export type DemoLanguage = "he" | "ru" | "en";
export type DemoAccent = "amber" | "blue" | "emerald" | "rose" | "violet";
export type DemoIcon = "bolt" | "wrench" | "scissors" | "health" | "food" | "home" | "star";
export type DemoArt = "person" | "before_after" | "tip" | "review" | "video" | "steps";

export interface DemoService { title: string; text: string }
export interface DemoPost { label: string; text: string; art: DemoArt }

/** Everything an example page shows. */
export interface DemoContent {
  language: DemoLanguage;
  accent: DemoAccent;
  icon: DemoIcon;
  businessName: string;
  headline: string;
  about: string;
  phone: string;
  area: string;
  services: DemoService[];
  posts: DemoPost[];
  steps: string[];
}
