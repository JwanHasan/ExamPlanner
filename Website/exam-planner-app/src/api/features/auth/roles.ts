import type { AuthUser } from "../../authTypes.ts";

export const isAdmin = (user: AuthUser | null): boolean => user?.role?.toLowerCase() === "admin";

export const homePathFor = (user: AuthUser | null): string => (isAdmin(user) ? "/Main" : "/plan");
