using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GCEd
{
	static class Mutator
	{
		public static void Delete(GProgram program, IEnumerable<GOperation> operations)
		{
			var lnos = program.GetLNOForOperations(operations);
			foreach (var (_, node, _, _, _) in lnos)
			{
				program.Lines.Remove(node);
			}
		}

		public static void AppendLines(GProgram program, GOperation? baseOperation, bool before, IEnumerable<GLine> lines)
		{
			if (program.Lines.Count == 0)
			{
				foreach (var line in lines) program.Lines.AddLast(line);
				return;
			}

			LinkedListNode<GLine>? baseNode = null;
			LinkedListNode<GLine>? marker = null;

			if (baseOperation != null) baseNode = program.Lines.Find(baseOperation.Line);
			if (baseNode == null) baseNode = before ? program.Lines.First : program.Lines.Last;
			if (baseNode == null) baseNode = marker = program.Lines.AddFirst(new GLine());
			else if (before) baseNode = marker = program.Lines.AddBefore(baseNode, new GLine());

			foreach (var line in lines) baseNode = program.Lines.AddAfter(baseNode, line);

			if (marker != null) program.Lines.Remove(marker);
		}

		public static void ToggleComment(IEnumerable<GLine> lines)
		{
			if (!lines.Any()) return;
			if (lines.First().Instruction == GInstruction.Comment) UncommentLines(lines);
			else CommentLines(lines);
		}

		public static void CommentLines(IEnumerable<GLine> lines)
		{
			foreach (var line in lines)
			{
				if (line.Instruction == GInstruction.Comment) continue;
				line.Parse("; " + line.ToString());
			}
		}

		public static void UncommentLines(IEnumerable<GLine> lines)
		{
			foreach (var line in lines)
			{
				if (line.Instruction != GInstruction.Comment) continue;
				line.Parse(line.ToString().Substring(1).TrimStart());
			}
		}

		public static void ConvertToAbsolute(GProgram program, IEnumerable<GOperation> operations)
		{
			var lnos = program.GetLNOForOperations(operations.Where(operation => !operation.Absolute));
			foreach (var (line, node, operation, previousInExtent, nextInExtent) in lnos)
			{
				if (line.Instruction == GInstruction.G91) program.Lines.Remove(node);
				if (previousInExtent == null && node.Previous != null && node.Previous.Value is GLine previousLine)
				{
					if (previousLine.Instruction == GInstruction.G91) program.Lines.Remove(node.Previous!);
					else if (previousLine.Instruction != GInstruction.G90) program.Lines.AddBefore(node, new GLine { Instruction = GInstruction.G90 });
				}

				if (nextInExtent == null && node.Next != null && node.Next.Value is GLine nextLine)
				{
					if (nextLine.Instruction == GInstruction.G90) program.Lines.Remove(node.Next!);
					else if (nextLine.Instruction != GInstruction.G91) program.Lines.AddAfter(node, new GLine { Instruction = GInstruction.G91 });
				}

				if (line.IsVisible) line.XY = operation.AbsEnd;
			}
		}

		public static void ConvertToRelative(GProgram program, IEnumerable<GOperation> operations)
		{
			var lnos = program.GetLNOForOperations(operations.Where(operation => operation.Absolute));
			foreach (var (line, node, operation, previousInExtent, nextInExtent) in lnos)
			{
				if (line.Instruction == GInstruction.G90) program.Lines.Remove(node);
				if (previousInExtent == null && node.Previous != null && node.Previous.Value is GLine previousLine)
				{
					if (previousLine.Instruction == GInstruction.G90) program.Lines.Remove(node.Previous!);
					else if (previousLine.Instruction != GInstruction.G91) program.Lines.AddBefore(node, new GLine { Instruction = GInstruction.G91 });
				}

				if (nextInExtent == null && node.Next != null && node.Next.Value is GLine nextLine)
				{
					if (nextLine.Instruction == GInstruction.G91) program.Lines.Remove(node.Next!);
					else if (nextLine.Instruction != GInstruction.G90) program.Lines.AddAfter(node, new GLine { Instruction = GInstruction.G90 });
				}

				if (line.IsVisible) line.XY = operation.AbsEnd - operation.AbsStart;
			}
		}

		public static void Translate(GProgram program, IEnumerable<GOperation> operations, Vector2 offset)
		{
			var matrix = Matrix3x2.CreateTranslation(offset);
			Transform(program, operations, matrix);
		}

		public static void Rotate(GProgram program, IEnumerable<GOperation> operations, Vector2 center, float angle)
		{
			var matrix = Matrix3x2.CreateRotation((float)(angle * Math.PI / 180f), center);
			Transform(program, operations, matrix);
		}

		public static void Scale(GProgram program, IEnumerable<GOperation> operations, Vector2 center, float amount)
		{
			var matrix = Matrix3x2.CreateScale(amount, center);
			Transform(program, operations, matrix);
		}

		private static void Transform(GProgram program, IEnumerable<GOperation> operations, Matrix3x2 matrix)
		{
			var lnos = program.GetLNOForOperations(operations);
			foreach (var (line, node, operation, previousInExtent, nextInExtent) in lnos)
			{
				var newStart = Vector2.Transform(operation.AbsStart, matrix);
				var newEnd = Vector2.Transform(operation.AbsEnd, matrix);

				if (operation.Line.Directive == Directive.Line || operation.Line.Directive == Directive.Circle)
				{
					line.XY = newStart;
					line.IJ = newEnd - newStart;
					continue;
				}

				if (operation.Absolute)
				{
					line.XY = newEnd;

					if (previousInExtent == null && operation.AbsStart != newStart)
					{
						if (node.Previous?.Value is GLine previousLine && previousLine.Instruction == GInstruction.G0) previousLine.XY = newStart;
						else if (line.Instruction == GInstruction.G0) line.XY = newEnd;
						else program.Lines.AddBefore(node, new GLine { Instruction = GInstruction.G0, XY = newStart });
					}

					if (nextInExtent == null && operation.AbsEnd != newEnd)
					{
						if (node.Next?.Value is GLine nextLine && nextLine.Instruction == GInstruction.G0) { }
						else if (line.Instruction == GInstruction.G0) line.XY = operation.AbsEnd;
						else program.Lines.AddAfter(node, new GLine { Instruction = GInstruction.G0, XY = operation.AbsEnd });
					}
				}
				else
				{
					line.XY = newEnd - newStart;

					if (previousInExtent == null && operation.AbsStart != newStart)
					{
						if (node.Previous?.Value is GLine previousLine && previousLine.Instruction == GInstruction.G0) previousLine.XY += newStart - operation.AbsStart;
						else if (line.Instruction == GInstruction.G0) line.XY = newEnd - operation.AbsStart;
						else program.Lines.AddBefore(node, new GLine { Instruction = GInstruction.G0, XY = newStart - operation.AbsStart });
					}

					if (nextInExtent == null && operation.AbsEnd != newEnd)
					{
						if (node.Next?.Value is GLine nextLine && nextLine.Instruction == GInstruction.G0) nextLine.XY -= newEnd - operation.AbsEnd;
						else if (line.Instruction == GInstruction.G0) line.XY = operation.AbsEnd - newStart;
						else program.Lines.AddAfter(node, new GLine { Instruction = GInstruction.G0, XY = operation.AbsEnd - newEnd });
					}
				}

				if (line.IsArc)
				{
					var newOffset = Vector2.Transform(operation.AbsOffset, matrix);
					newOffset -= newStart;
					line.IJ = newOffset;
				}
			}
		}

		public static void ConvertToOutline(GProgram program, IEnumerable<GOperation> operations, float distance, bool leftFirst, bool skipLeft, bool skipRight, bool bothForward)
		{
			var leftOutline = new GProgram();
			var rightOutline = new GProgram();

			var lnos = program.GetLNOForOperations(operations);
			foreach (var (line, node, operation, previousInExtent, nextInExtent) in lnos)
			{
				if (!line.IsVisible) continue;
				if (Geometry.LineLength(line.XY) == 0) continue;

				var currTangents = Geometry.TangentsForOperation(operation);
				var (startTangent, endTangent) = Geometry.TangentsForOperation(operation, previousInExtent, nextInExtent);
				var startNormal = Geometry.Normal(startTangent);
				var endNormal = Geometry.Normal(endTangent);
				var startDistance = distance / Vector2.Dot(currTangents.startTangent, startTangent);
				var endDistance = distance / Vector2.Dot(currTangents.endTangent, endTangent);
				var leftStartOffset = startNormal * startDistance;
				var rightStartOffset = -startNormal * startDistance;
				var leftEndOffset = endNormal * endDistance;
				var rightEndOffset = -endNormal * endDistance;
				var leftStart = operation.AbsStart + leftStartOffset;
				var rightStart = operation.AbsStart + rightStartOffset;
				var leftEnd = operation.AbsEnd + leftEndOffset;
				var rightEnd = operation.AbsEnd + rightEndOffset;

				if (previousInExtent == null)
				{
					if (leftFirst || bothForward) leftOutline.Lines.AddLast(new GLine { Instruction = GInstruction.G0, XY = leftStart });
					if (!leftFirst || bothForward) rightOutline.Lines.AddLast(new GLine { Instruction = GInstruction.G0, XY = rightStart });
				}

				var leftSegment = line.Clone();
				leftSegment.XY = leftFirst || bothForward ? leftEnd : leftStart;
				if (leftSegment.IsArc)
				{
					if (!leftFirst && !bothForward) leftSegment.Instruction = leftSegment.Instruction == GInstruction.G2 ? GInstruction.G3 : GInstruction.G2;
					var (angle, sweep) = Geometry.AngleAndSweepForArc(operation.AbsStart, operation.AbsEnd, operation.AbsOffset, operation.Line.Instruction == GInstruction.G2);
					var radius = Geometry.LineLength(operation.AbsStart, operation.AbsOffset) + (operation.Line.Instruction == GInstruction.G2 ? distance : -distance);
					var midpointAngle = Math.PI * (angle + sweep / 2) / 180f;
					var midpointOffset = new Vector2((float)(Math.Cos(midpointAngle) * radius), (float)(Math.Sin(midpointAngle) * radius));
					var midpoint = operation.AbsOffset + midpointOffset;
					var center = Geometry.CircleCenterFromThreePoints(leftEnd, leftStart, midpoint);
					leftSegment.IJ = leftFirst || bothForward ? center - leftStart : center - leftEnd;
				}
				if (leftFirst || bothForward) leftOutline.Lines.AddLast(leftSegment);
				else leftOutline.Lines.AddFirst(leftSegment);

				var rightSegment = line.Clone();
				rightSegment.XY = !leftFirst || bothForward ? rightEnd : rightStart;
				if (rightSegment.IsArc)
				{
					if (leftFirst && !bothForward) rightSegment.Instruction = rightSegment.Instruction == GInstruction.G2 ? GInstruction.G3 : GInstruction.G2;
					var (angle, sweep) = Geometry.AngleAndSweepForArc(operation.AbsStart, operation.AbsEnd, operation.AbsOffset, operation.Line.Instruction == GInstruction.G2);
					var radius = Geometry.LineLength(operation.AbsStart, operation.AbsOffset) + (operation.Line.Instruction == GInstruction.G2 ? -distance : distance);
					var midpointAngle = Math.PI * (angle + sweep / 2) / 180f;
					var midpointOffset = new Vector2((float)(Math.Cos(midpointAngle) * radius), (float)(Math.Sin(midpointAngle) * radius));
					var midpoint = operation.AbsOffset + midpointOffset;
					var center = Geometry.CircleCenterFromThreePoints(rightEnd, rightStart, midpoint);
					rightSegment.IJ = !leftFirst || bothForward ? center - rightStart : center - rightEnd;
				}
				if (!leftFirst || bothForward) rightOutline.Lines.AddLast(rightSegment);
				else rightOutline.Lines.AddFirst(rightSegment);

				if (nextInExtent == null)
				{
					if (leftFirst && !bothForward) rightOutline.Lines.AddFirst(new GLine { Instruction = GInstruction.G0, XY = rightEnd });
					if (leftFirst) rightOutline.Lines.AddLast(new GLine { Instruction = GInstruction.G0, XY = operation.AbsEnd });
					if (!leftFirst && !bothForward) leftOutline.Lines.AddFirst(new GLine { Instruction = GInstruction.G0, XY = leftEnd });
					if (!leftFirst) leftOutline.Lines.AddLast(new GLine { Instruction = GInstruction.G0, XY = operation.AbsEnd });
				}

				if (nextInExtent == null)
				{
					var insertionPoint = node;
					if (leftFirst) foreach (var newLine in leftOutline.Lines) insertionPoint = program.Lines.AddAfter(insertionPoint, newLine);
					if (!skipRight) foreach (var newLine in rightOutline.Lines) insertionPoint = program.Lines.AddAfter(insertionPoint, newLine);
					if (!leftFirst && !skipLeft) foreach (var newLine in leftOutline.Lines) insertionPoint = program.Lines.AddAfter(insertionPoint, newLine);

					rightOutline.Lines.Clear();
					leftOutline.Lines.Clear();
				}

				program.Lines.Remove(node);
			}
		}

		public static void RemoveRedundantG0(GProgram program, IEnumerable<GOperation> operations)
		{
			var lnos = program.GetLNOForOperations(operations);
			LinkedListNode<GLine>? prevG0 = null;
			foreach (var (line, node, operation, previousInExtent, nextInExtent) in lnos)
			{
				if (line.Instruction != GInstruction.G0 || line.Z.HasValue || (!line.X.HasValue && !line.Y.HasValue))
				{
					prevG0 = null;
					continue;
				}
				if (prevG0 != null && previousInExtent != null)
				{
					program.Lines.Remove(prevG0);
					if (!operation.Absolute)
					{
						if (prevG0.Value.X.HasValue) line.X = (line.X ?? 0) + prevG0.Value.X.Value;
						if (prevG0.Value.Y.HasValue) line.Y = (line.Y ?? 0) + prevG0.Value.Y.Value;
					}
				}
				prevG0 = node;
			}
		}

		public static void RemoveRedundantG1(GProgram program, IEnumerable<GOperation> operations)
		{
			var lnos = program.GetLNOForOperations(operations);
			LinkedListNode<GLine>? prevG1 = null;
			GOperation? prevOperation = null;
			foreach (var (line, node, operation, previousInExtent, nextInExtent) in lnos)
			{
				if (line.Instruction != GInstruction.G1 || operation.AbsZStart != operation.AbsZEnd || line.S.HasValue || line.F.HasValue)
				{
					prevG1 = null;
					prevOperation = null;
					continue;
				}
				if (prevG1 != null && prevOperation != null && previousInExtent != null)
				{
					var prevDistance = Geometry.LineLength(prevOperation.AbsStart, operation.AbsEnd);
					var curDistance = Geometry.LineLength(operation.AbsStart, operation.AbsEnd);
					var prevAngle = Geometry.LineAngle(prevOperation.AbsStart, prevOperation.AbsEnd);
					var newAngle = Geometry.LineAngle(operation.AbsStart, operation.AbsEnd);
					var diffAngleDeg = Math.Abs(prevAngle - newAngle) * 180 / Math.PI;
					if (diffAngleDeg < 1f || (prevDistance < 0.1f && curDistance < 0.1f && diffAngleDeg < 15f))
					{
						program.Lines.Remove(prevG1);
						if (!operation.Absolute)
						{
							if (prevG1.Value.X.HasValue) line.X = (line.X ?? 0) + prevG1.Value.X.Value;
							if (prevG1.Value.Y.HasValue) line.Y = (line.Y ?? 0) + prevG1.Value.Y.Value;
						}
						operation.AbsXStart = prevOperation.AbsXStart;
						operation.AbsYStart = prevOperation.AbsYStart;
						operation.AbsZStart = prevOperation.AbsZStart;
					}
				}
				prevG1 = node;
				prevOperation = operation;
			}
		}

		public static void OptimizeOrder(GProgram program, IEnumerable<GOperation> operations)
		{
			var lnos = program.GetLNOForOperations(operations).ToList();
			var extent = new List<LineNodeOperation>();
			foreach (var lno in lnos)
			{
				extent.Add(lno);
				if (lno.NextInExtent == null)
				{
					var blocks = GroupBlocks(extent);
					var bestResult = Single.PositiveInfinity;
					var bestMetrics = (int[])null!;
					foreach (var metrics in (int[][])[[1, 0, 0, 0], [1, 0, 0, 0], [1, 1, 0, 0], [0, 0, 1, 1], [0, 0, 1, 10], [0, 0, 10, 1], [1, 0, 1, 0], [1, 0, 0, 1], [0, 1, 1, 0], [0, 1, 0, 1]])
					{
						var result = OptimizeExtent(program, blocks, metrics, true);
						if (result > bestResult) continue;
						bestMetrics = metrics;
						bestResult = result;
					}
					OptimizeExtent(program, blocks, bestMetrics, false);
					extent.Clear();
				}
			}

			List<List<LineNodeOperation>> GroupBlocks(List<LineNodeOperation> lnos)
			{
				var blocks = new List<List<LineNodeOperation>>();
				var currentBlock = new List<LineNodeOperation>();
				foreach (var lno in lnos)
				{
					if (lno.Line.Instruction == GInstruction.G0)
					{
						if (currentBlock.Count(e => e.Line.Instruction != GInstruction.G0) > 0)
						{
							blocks.Add(currentBlock);
							currentBlock = [];
						}
					}
					currentBlock.Add(lno);
				}
				if (currentBlock.Count > 0) blocks.Add(currentBlock);
				return blocks;
			}

			float OptimizeExtent(GProgram program, List<List<LineNodeOperation>> blocks, int[] metrics, bool computeOnly)
			{
				var totalDistance = 0f;
				var insertionPoint = blocks.First().First().Node.Previous;
				var position = Vector2.Zero;
				var usedBlocks = new HashSet<List<LineNodeOperation>>();
				while (blocks.Count > usedBlocks.Count)
				{
					var bestDistance = Single.PositiveInfinity;
					var bestBlock = (List<LineNodeOperation>)null!;
					foreach (var block in blocks)
					{
						if (usedBlocks.Contains(block)) continue;
						var blockStart = block.First().Operation.AbsEnd;
						var distanceToOrigin = Geometry.LineLength(blockStart);
						var distanceToPosition = Geometry.LineLength(position, blockStart);
						var summedDistance = distanceToOrigin * metrics[0] + distanceToPosition * metrics[1] + blockStart.X * metrics[2] + blockStart.Y * metrics[3];
						if (summedDistance > bestDistance) continue;
						bestDistance = summedDistance;
						bestBlock = block;
					}

					totalDistance += bestDistance;
					position = bestBlock.Last().Operation.AbsEnd;
					usedBlocks.Add(bestBlock);

					if (computeOnly) continue;
					foreach (var lno in bestBlock)
					{
						program.Lines.Remove(lno.Node);
						if (lno.Operation.Absolute) lno.Line.XY = lno.Operation.AbsEnd;
						if (insertionPoint == null) program.Lines.AddFirst(lno.Node);
						else program.Lines.AddAfter(insertionPoint, lno.Node);
						insertionPoint = lno.Node;
					}
				}
				return totalDistance;
			}
		}
	}
}
