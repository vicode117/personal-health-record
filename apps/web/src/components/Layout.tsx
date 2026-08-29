import { useQuery } from "@tanstack/react-query";
import { HeartPulse, LogOut } from "lucide-react";
import { Link, NavLink, Outlet, useNavigate } from "react-router";

import { meOptions, useLogout } from "@/api/queries";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";

function navLinkClass({ isActive }: { isActive: boolean }) {
  return cn(
    "rounded-md px-3 py-1.5 text-sm transition-colors",
    isActive ? "bg-accent font-medium text-accent-foreground" : "text-muted-foreground hover:text-foreground",
  );
}

export function Layout() {
  const { data: me } = useQuery(meOptions());
  const logout = useLogout();
  const navigate = useNavigate();

  return (
    <div className="min-h-dvh">
      <header className="border-b bg-card">
        <div className="mx-auto flex h-14 max-w-5xl items-center gap-2 px-4">
          <Link to="/" className="mr-2 flex items-center gap-2 font-semibold">
            <HeartPulse className="size-5 text-primary" aria-hidden />
            <span>Health Records</span>
          </Link>
          <nav className="ml-auto flex items-center gap-1">
            <NavLink to="/" end className={navLinkClass}>
              Dashboard
            </NavLink>
            <NavLink to="/timeline" className={navLinkClass}>
              Timeline
            </NavLink>
            <NavLink to="/documents" className={navLinkClass}>
              Documents
            </NavLink>
            <NavLink to="/health" className={navLinkClass}>
              Health
            </NavLink>
            <NavLink to="/ask" className={navLinkClass}>
              Ask
            </NavLink>
            <NavLink to="/trash" className={navLinkClass}>
              Trash
            </NavLink>
          </nav>
          <div className="ml-2 flex items-center gap-2 border-l pl-3">
            {me?.authenticated ? (
              <span className="hidden text-sm text-muted-foreground sm:inline">{me.username}</span>
            ) : null}
            <Button
              variant="ghost"
              size="sm"
              onClick={() => logout.mutate(undefined, { onSuccess: () => navigate("/login", { replace: true }) })}
            >
              <LogOut aria-hidden />
              Sign out
            </Button>
          </div>
        </div>
      </header>
      <main className="mx-auto max-w-5xl px-4 py-6">
        <Outlet />
      </main>
    </div>
  );
}
