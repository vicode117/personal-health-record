import { useQuery } from "@tanstack/react-query";
import { Loader2, HeartPulse } from "lucide-react";
import { useState } from "react";
import { Navigate, useNavigate } from "react-router";
import { toast } from "sonner";

import { meOptions, useLogin } from "@/api/queries";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";

export function LoginPage() {
  const meQuery = useQuery(meOptions());
  const login = useLogin();
  const navigate = useNavigate();
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");

  if (meQuery.isPending) {
    return (
      <div className="flex min-h-dvh items-center justify-center bg-background">
        <Loader2 className="size-6 animate-spin text-muted-foreground" />
      </div>
    );
  }

  if (meQuery.data?.authenticated) {
    return <Navigate to="/" replace />;
  }

  const errorMessage = login.isError
    ? login.error instanceof Error
      ? login.error.message
      : "Sign in failed."
    : null;

  return (
    <div className="flex min-h-dvh items-center justify-center bg-background px-4">
      <Card className="w-full max-w-sm">
        <CardHeader className="items-center text-center">
          <HeartPulse className="size-8 text-primary" aria-hidden />
          <CardTitle className="text-lg">Health Records</CardTitle>
          <CardDescription>Sign in to your personal medical records.</CardDescription>
        </CardHeader>
        <CardContent>
          <form
            className="space-y-4"
            onSubmit={(event) => {
              event.preventDefault();
              login.mutate(
                { username, password },
                {
                  onSuccess: () => navigate("/", { replace: true }),
                  onError: (error) => {
                    if (error instanceof Error && error.message.includes("Request failed")) {
                      toast.error("Sign in failed. Check your username and password.");
                    }
                  },
                },
              );
            }}
          >
            <div className="space-y-2">
              <Label htmlFor="login-username">Username</Label>
              <Input
                id="login-username"
                autoComplete="username"
                value={username}
                onChange={(event) => setUsername(event.target.value)}
                required
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="login-password">Password</Label>
              <Input
                id="login-password"
                type="password"
                autoComplete="current-password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                required
              />
            </div>
            {errorMessage ? <p className="text-sm text-destructive">{errorMessage}</p> : null}
            <Button type="submit" className="w-full" disabled={login.isPending}>
              {login.isPending ? "Signing in…" : "Sign in"}
            </Button>
          </form>
        </CardContent>
      </Card>
    </div>
  );
}
