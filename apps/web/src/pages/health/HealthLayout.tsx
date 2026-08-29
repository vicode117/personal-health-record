import { NavLink, Outlet } from "react-router";

import { cn } from "@/lib/utils";

const tabs = [
  { to: "/health/labs", label: "Lab results" },
  { to: "/health/medications", label: "Medications" },
  { to: "/health/conditions", label: "Conditions" },
  { to: "/health/allergies", label: "Allergies" },
];

export function HealthLayout() {
  return (
    <div>
      <div className="mb-4">
        <h1 className="text-xl font-semibold">Health data</h1>
        <p className="text-sm text-muted-foreground">
          Structured entries with their original values, units, and source references.
        </p>
      </div>
      <nav className="mb-5 flex gap-1 border-b pb-2">
        {tabs.map((tab) => (
          <NavLink
            key={tab.to}
            to={tab.to}
            className={({ isActive }) =>
              cn(
                "rounded-md px-3 py-1.5 text-sm transition-colors",
                isActive ? "bg-accent font-medium text-accent-foreground" : "text-muted-foreground hover:text-foreground",
              )
            }
          >
            {tab.label}
          </NavLink>
        ))}
      </nav>
      <Outlet />
    </div>
  );
}
