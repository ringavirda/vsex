import { describe, expect, it } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { Link, MemoryRouter, Route, Routes } from "react-router-dom";
import { WikiFrame } from "../src/components/WikiFrame.js";

describe("WikiFrame", () => {
  // Fails if the phone Contents panel stays open after a link in it is followed.
  it("closes the Contents menu when a link in it is followed", () => {
    render(
      <MemoryRouter initialEntries={["/a/"]}>
        <Routes>
          <Route
            path="*"
            element={
              <WikiFrame sidebar={<Link to="/b/">Page b</Link>}>
                <p>article</p>
              </WikiFrame>
            }
          />
        </Routes>
      </MemoryRouter>
    );

    const toggle = screen.getByRole("button", { name: "Contents" });
    fireEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "true");

    fireEvent.click(screen.getByRole("link", { name: "Page b" }));
    expect(screen.getByRole("button", { name: "Contents" })).toHaveAttribute("aria-expanded", "false");
  });
});
