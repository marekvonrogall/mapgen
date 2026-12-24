import os
from typing import Any

from PIL import Image, ImageDraw

from .base import GameMode, GameModeContext, RenderResult

MIN_BINGO_LINE_WIDTH = 4


def draw_bingo_line(
    draw: ImageDraw.ImageDraw,
    start_x: int,
    start_y: int,
    end_x: int,
    end_y: int,
    width: int,
    color: str,
) -> None:
    steps = max(abs(end_x - start_x), abs(end_y - start_y))

    for step in range(steps + 1):
        x = start_x + (end_x - start_x) * step // steps
        y = start_y + (end_y - start_y) * step // steps
        draw.ellipse([x, y, x + width - 1, y + width - 1], fill=color)


def draw_line(
    draw: ImageDraw.ImageDraw,
    types: list[str],
    cell_x: int,
    cell_y: int,
    cell_width: int,
    color: str,
    padding: int,
) -> None:
    for line_type in types:
        match line_type:
            case "top-left":
                draw.polygon(
                    [
                        (cell_x, cell_y),
                        (cell_x + (cell_width // 2) - 1, cell_y),
                        (cell_x + (cell_width // 2) - 1, cell_y + padding - 1),
                        (cell_x, cell_y + padding - 1),
                    ],
                    fill=color,
                )
                draw.polygon(
                    [
                        (cell_x, cell_y),
                        (cell_x + padding - 1, cell_y),
                        (cell_x + padding - 1, cell_y + (cell_width // 2) - 1),
                        (cell_x, cell_y + (cell_width // 2) - 1),
                    ],
                    fill=color,
                )
            case "top-right":
                draw.polygon(
                    [
                        (cell_x + (cell_width // 2), cell_y),
                        (cell_x + cell_width - 1, cell_y),
                        (cell_x + cell_width - 1, cell_y + padding - 1),
                        (cell_x + (cell_width // 2), cell_y + padding - 1),
                    ],
                    fill=color,
                )
                draw.polygon(
                    [
                        (cell_x + cell_width - padding, cell_y),
                        (cell_x + cell_width - 1, cell_y),
                        (cell_x + cell_width - 1, cell_y + (cell_width // 2) - 1),
                        (cell_x + cell_width - padding, cell_y + (cell_width // 2) - 1),
                    ],
                    fill=color,
                )
            case "bottom-left":
                draw.polygon(
                    [
                        (cell_x, cell_y + cell_width - padding),
                        (cell_x + (cell_width // 2) - 1, cell_y + cell_width - padding),
                        (cell_x + (cell_width // 2) - 1, cell_y + cell_width - 1),
                        (cell_x, cell_y + cell_width - 1),
                    ],
                    fill=color,
                )
                draw.polygon(
                    [
                        (cell_x, cell_y + (cell_width // 2)),
                        (cell_x + padding - 1, cell_y + (cell_width // 2)),
                        (cell_x + padding - 1, cell_y + cell_width - 1),
                        (cell_x, cell_y + cell_width - 1),
                    ],
                    fill=color,
                )
            case "bottom-right":
                draw.polygon(
                    [
                        (cell_x + (cell_width // 2), cell_y + cell_width - padding),
                        (cell_x + cell_width - 1, cell_y + cell_width - padding),
                        (cell_x + cell_width - 1, cell_y + cell_width - 1),
                        (cell_x + (cell_width // 2), cell_y + cell_width - 1),
                    ],
                    fill=color,
                )
                draw.polygon(
                    [
                        (cell_x + cell_width - padding, cell_y + (cell_width // 2)),
                        (cell_x + cell_width - 1, cell_y + (cell_width // 2)),
                        (cell_x + cell_width - 1, cell_y + cell_width - 1),
                        (cell_x + cell_width - padding, cell_y + cell_width - 1),
                    ],
                    fill=color,
                )
            case _:
                continue


def get_bingo_lines(grid_size: int) -> list[list[tuple[int, int]]]:
    size = range(grid_size)
    rows = [[(i, j) for j in size] for i in size]
    columns = [[(j, i) for j in size] for i in size]
    diagonals = [
        [(i, i) for i in size],
        [(i, grid_size - i - 1) for i in size],
    ]
    return rows + columns + diagonals


def detect_bingos(
    grid_size: int,
    items: list[dict[str, Any]],
    team_names: list[str],
) -> list[tuple[list[tuple[int, int]], list[str]]]:
    completed: dict[tuple[int, int], set[str]] = {}
    for item in items:
        teams = {team for team, value in item.get("completed", {}).items() if value}
        completed.setdefault((item["row"], item["column"]), set()).update(teams)

    bingos = []
    for line in get_bingo_lines(grid_size):
        winners = [
            team
            for team in team_names
            if all(team in completed.get(cell, set()) for cell in line)
        ]
        if winners:
            bingos.append((line, winners))

    return bingos


def draw_bingos(
    bingos: list[tuple[list[tuple[int, int]], list[str]]],
    draw: ImageDraw.ImageDraw,
    grid_params: dict[str, int],
    teams: dict[str, dict[str, Any]],
) -> None:
    cell_width = grid_params["cell_width"]
    cell_distance = cell_width + grid_params["line_width"]

    width = max(grid_params["line_width"], MIN_BINGO_LINE_WIDTH)
    width -= (cell_width - width) % 2
    offset = grid_params["border_width"] + (cell_width - width) // 2

    for line, winners in bingos:
        (start_row, start_column), (end_row, end_column) = line[0], line[-1]

        for team_name in winners:
            draw_bingo_line(
                draw,
                offset + start_column * cell_distance,
                offset + start_row * cell_distance,
                offset + end_column * cell_distance,
                offset + end_row * cell_distance,
                width,
                str(teams[team_name]["color"]),
            )


class BingoGameMode(GameMode):
    def render(self, context: GameModeContext) -> RenderResult:
        if context.grid_params is None:
            msg = "Grid parameters are required for bingo rendering."
            raise ValueError(msg)

        used_width = (
            context.grid_params["cell_width"] * context.grid_size
            + context.grid_params["line_width"] * (context.grid_size - 1)
            + context.grid_params["border_width"] * 2
        )

        if context.grid_params["line_width"] > 0:
            for i in range(context.grid_size - 1):
                x = (
                    context.grid_params["border_width"]
                    + (i + 1) * context.grid_params["cell_width"]
                    + i * context.grid_params["line_width"]
                )
                context.draw.polygon(
                    [
                        (x, 0),
                        (x + context.grid_params["line_width"] - 1, 0),
                        (x + context.grid_params["line_width"] - 1, used_width - 1),
                        (x, used_width - 1),
                    ],
                    fill=context.line_color,
                )

                y = (
                    context.grid_params["border_width"]
                    + (i + 1) * context.grid_params["cell_width"]
                    + i * context.grid_params["line_width"]
                )
                context.draw.polygon(
                    [
                        (0, y),
                        (used_width - 1, y),
                        (used_width - 1, y + context.grid_params["line_width"] - 1),
                        (0, y + context.grid_params["line_width"] - 1),
                    ],
                    fill=context.line_color,
                )

        if context.grid_params["border_width"] > 0:
            context.draw.rectangle(
                (0, 0, used_width - 1, used_width - 1),
                outline=context.border_color,
                width=context.grid_params["border_width"],
            )

        for item in context.items:
            if (
                item["row"] + 1 > context.grid_size
                or item["column"] + 1 > context.grid_size
            ):
                continue

            row = item["row"]
            column = item["column"]
            texture_name = item["sprite"]

            completed_teams = []
            if "completed" in item:
                completed_teams = [
                    team for team, value in item.get("completed", {}).items() if value
                ]

            texture_path = os.path.join(context.textures_dir, f"{texture_name}")
            if not os.path.exists(texture_path):
                msg = f"Invalid texture {texture_name} provided."
                raise ValueError(msg)

            texture_image = Image.open(texture_path)
            if texture_image.mode != "RGBA":
                texture_image = texture_image.convert("RGBA")

            cell_x = context.grid_params["border_width"] + column * (
                context.grid_params["cell_width"] + context.grid_params["line_width"]
            )
            cell_y = context.grid_params["border_width"] + row * (
                context.grid_params["cell_width"] + context.grid_params["line_width"]
            )

            x0 = cell_x + context.grid_params["padding"]
            y0 = cell_y + context.grid_params["padding"]
            x1 = x0 + context.grid_params["asset_width"]
            y1 = y0 + context.grid_params["asset_width"]

            texture_image = texture_image.resize(
                (x1 - x0, y1 - y0), resample=Image.Resampling.NEAREST
            )
            context.image.alpha_composite(texture_image, (x0, y0))

            if completed_teams:
                for completed_team in completed_teams:
                    team = context.teams.get(completed_team)
                    if team is None:
                        msg = f"Invalid team key entered ({completed_team} in 'completed' section of '{texture_name}' [row {row}, column {column}])."
                        raise ValueError(msg)

                    rect_color = str(team["color"])
                    placement = team["placement"]

                    if not rect_color or not placement:
                        msg = f"Invalid team key entered ({completed_team} in 'completed' section of '{texture_name}' [row {row}, column {column}])."
                        raise ValueError(msg)

                    types: list[str] = []
                    if context.grid_params["padding"] > 0:
                        match placement:
                            case "top":
                                types.append("top-left")
                                types.append("top-right")
                            case "bottom":
                                types.append("bottom-left")
                                types.append("bottom-right")
                            case "left":
                                types.append("top-left")
                                types.append("bottom-left")
                            case "right":
                                types.append("top-right")
                                types.append("bottom-right")
                            case "full":
                                context.draw.rectangle(
                                    (
                                        cell_x,
                                        cell_y,
                                        cell_x + context.grid_params["cell_width"] - 1,
                                        cell_y + context.grid_params["cell_width"] - 1,
                                    ),
                                    outline=rect_color,
                                    width=context.grid_params["padding"],
                                )
                            case _:
                                types.append(placement)

                        draw_line(
                            context.draw,
                            types,
                            cell_x,
                            cell_y,
                            context.grid_params["cell_width"],
                            rect_color,
                            context.grid_params["padding"],
                        )

        return RenderResult(image=context.image, used_width=used_width)

    def check_win(
        self, context: GameModeContext, render_result: RenderResult
    ) -> list[str] | None:
        if context.grid_params is None:
            return None

        team_names = list(context.teams.keys())
        bingos = detect_bingos(context.grid_size, context.items, team_names)

        if context.grid_size > 1:
            draw_bingos(bingos, context.draw, context.grid_params, context.teams)

        winners = [
            team for team in team_names if any(team in teams for _, teams in bingos)
        ]
        return winners or None
